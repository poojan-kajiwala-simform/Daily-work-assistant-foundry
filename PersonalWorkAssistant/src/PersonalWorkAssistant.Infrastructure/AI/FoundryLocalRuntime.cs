using System.Diagnostics;
using System.Text;
using Microsoft.AI.Foundry.Local;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PersonalWorkAssistant.Application.AI;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Infrastructure.AI;

/// <summary>
/// Owns the Microsoft Foundry Local runtime for the lifetime of the app: initialization, model download/load, status,
/// serialized inference (one request at a time, with timeout and cancellation) and embeddings.
/// All inference is local. There is deliberately no fallback to any external AI service.
/// </summary>
public sealed class FoundryLocalRuntime(
    IOptionsMonitor<AiOptions> options,
    ILogger<FoundryLocalRuntime> logger,
    IServiceScopeFactory scopes,
    AiConfigWriter configWriter) : IAiRuntimeStatus, ILocalAIService, IEmbeddingService, IAiRuntimeController, IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly SemaphoreSlim _managerLock = new(1, 1);
    private readonly SemaphoreSlim _chatGate = new(1, 1);   // local models handle one generation at a time
    private readonly SemaphoreSlim _embedGate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();

    private AiState _state = AiState.Unavailable;
    private string _message = "Local AI has not been started.";
    private int? _progress;
    private IModel? _chat;
    private IModel? _embed;
    private string? _chatName, _embedName;
    private string? _embedNote;
    private Task? _initTask;
    private (string Chat, string? Embedding)? _override;

    // ------------------------------------------------------------ status

    public AiStatusDto GetStatus()
    {
        lock (_gate)
        {
            var msg = _message + (_state == AiState.Available && _embedNote is not null ? " " + _embedNote : "");
            return new AiStatusDto(_state, msg, _chatName ?? Models.Chat, _embedName ?? Models.Embedding, _progress, _embed is not null);
        }
    }

    public bool IsAvailable => _embed is not null;
    public string? ModelName => _embedName;

    private (string Chat, string? Embedding) Models =>
        _override ?? (options.CurrentValue.ChatModel, string.IsNullOrWhiteSpace(options.CurrentValue.EmbeddingModel) ? null : options.CurrentValue.EmbeddingModel);

    private void Set(AiState state, string message, int? progress = null)
    {
        lock (_gate) { _state = state; _message = message; _progress = progress; }
    }

    // ------------------------------------------------------ initialization

    public Task InitializeAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            if (_initTask is { IsCompleted: false }) return Task.CompletedTask; // already running
            _state = AiState.Initializing;
            _message = "Starting Foundry Local…";
            _progress = null;
            _initTask = Task.Run(() => RunInitializationAsync(_shutdown.Token));
        }
        return Task.CompletedTask;
    }

    private async Task RunInitializationAsync(CancellationToken ct)
    {
        try
        {
            var (chatAlias, embedAlias) = Models;
            var catalog = await GetCatalogAsync(ct);

            var chat = await catalog.GetModelAsync(chatAlias, ct)
                       ?? throw new InvalidOperationException($"The chat model '{chatAlias}' was not found in the Foundry Local catalog. Choose another model in Settings.");
            await PrepareAsync(chat, chatAlias, ct);

            lock (_gate)
            {
                _chat = chat; _chatName = chatAlias;
                _state = AiState.Available; _message = $"Ready. Chat model: {chatAlias}."; _progress = null;
            }
            logger.LogInformation("Local chat model {Model} is ready", chatAlias);

            if (!string.IsNullOrWhiteSpace(embedAlias)) await LoadEmbeddingAsync(catalog, embedAlias, ct);
        }
        catch (OperationCanceledException) { Set(AiState.Unavailable, "Local AI start was cancelled."); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Foundry Local initialization failed");
            Set(AiState.Error, Friendly(ex));
        }
    }

    private async Task LoadEmbeddingAsync(ICatalog catalog, string alias, CancellationToken ct)
    {
        try
        {
            var model = await catalog.GetModelAsync(alias, ct) ?? throw new InvalidOperationException($"Embedding model '{alias}' was not found.");
            await PrepareAsync(model, alias, ct, restoreAvailable: true);
            lock (_gate) { _embed = model; _embedName = alias; _embedNote = null; _progress = null; _message = $"Ready. Chat model: {_chatName}."; }
            logger.LogInformation("Local embedding model {Model} is ready", alias);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            // Chat keeps working; only semantic search degrades to keyword search.
            logger.LogWarning(ex, "Embedding model could not be loaded; semantic search disabled");
            lock (_gate) { _embed = null; _embedNote = $"Semantic search is off: {Friendly(ex)}"; _state = AiState.Available; _progress = null; _message = $"Ready. Chat model: {_chatName}."; }
        }
    }

    /// <summary>Downloads the model if it is not cached, then loads it, reporting progress through the status.</summary>
    private async Task PrepareAsync(IModel model, string alias, CancellationToken ct, bool restoreAvailable = false)
    {
        var keepAvailable = restoreAvailable;
        if (!await model.IsCachedAsync(ct))
        {
            if (!keepAvailable) Set(AiState.ModelLoading, $"Downloading {alias}…", 0);
            else lock (_gate) { _message = $"Ready. Downloading {alias} for semantic search…"; }
            var last = -1;
            await model.DownloadAsync(p =>
            {
                var pct = (int)Math.Clamp(p, 0, 100);
                if (pct == last) return;
                last = pct;
                if (!keepAvailable) Set(AiState.ModelLoading, $"Downloading {alias}…", pct);
                else lock (_gate) { _progress = pct; }
            }, ct);
        }
        if (!keepAvailable) Set(AiState.ModelLoading, $"Loading {alias} into memory…");
        if (!await model.IsLoadedAsync(ct)) await model.LoadAsync(ct);
    }

    private async Task<ICatalog> GetCatalogAsync(CancellationToken ct)
    {
        await _managerLock.WaitAsync(ct);
        try
        {
            if (!FoundryLocalManager.IsInitialized)
            {
                var o = options.CurrentValue;
                var config = new Configuration
                {
                    AppName = "PersonalWorkAssistant",
                    LogLevel = Microsoft.AI.Foundry.Local.LogLevel.Warning,
                    ModelCacheDir = string.IsNullOrWhiteSpace(o.ModelCacheDir) ? null! : o.ModelCacheDir,
                    DisableNonessentialTelemetry = true,
                };
                await FoundryLocalManager.CreateAsync(config, logger, ct);
            }
            return await FoundryLocalManager.Instance.GetCatalogAsync(ct);
        }
        finally { _managerLock.Release(); }
    }

    public async Task<IReadOnlyList<AiModelDto>> ListModelsAsync(CancellationToken ct)
    {
        var catalog = await GetCatalogAsync(ct);
        var models = await catalog.ListModelsAsync(ct);
        return models
            .Where(m => m.Info.Task is "chat-completion" or "embeddings")
            .Select(m => new AiModelDto(m.Alias, m.Id, m.Info.Task ?? "", m.Info.FileSizeMb, m.Info.ContextLength, m.Info.Cached))
            .OrderBy(m => m.Task).ThenBy(m => m.SizeMb ?? long.MaxValue).ToList();
    }

    public async Task SelectModelsAsync(string chatModel, string? embeddingModel, CancellationToken ct)
    {
        configWriter.SaveModels(chatModel, embeddingModel);
        _override = (chatModel, string.IsNullOrWhiteSpace(embeddingModel) ? null : embeddingModel);
        await UnloadAsync();
        await InitializeAsync(ct);
    }

    // ----------------------------------------------------------- inference

    public async Task<string> CompleteAsync(AiCompletionRequest request, CancellationToken ct)
    {
        var chat = RequireChat();
        var o = options.CurrentValue;
        var sw = Stopwatch.StartNew();
        string? error = null;

        // Requests are queued: the local model generates for one caller at a time.
        await _chatGate.WaitAsync(ct);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(10, o.RequestTimeoutSeconds)));

            using var session = new ChatSession(chat);
            using var req = new Request();
            foreach (var turn in request.Messages.Where(t => !string.IsNullOrWhiteSpace(t.Content))) // the SDK rejects empty messages
            {
                req.AddItem(turn.Role switch
                {
                    "system" => MessageItem.System(turn.Content),
                    "assistant" => MessageItem.Assistant(turn.Content),
                    _ => MessageItem.User(turn.Content),
                });
            }
            req.SetOptions(new RequestOptions
            {
                Search = new SearchOptions
                {
                    Temperature = (float)(request.Temperature ?? o.Temperature),
                    MaxOutputTokens = request.MaxTokens ?? o.MaxOutputTokens,
                },
            });

            try
            {
                using var _ = timeout.Token.Register(req.Cancel);
                using var response = await session.ProcessRequestAsync(req, timeout.Token);
                return ReadText(response);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                error = "timeout";
                throw new TimeoutException($"The local model did not answer within {o.RequestTimeoutSeconds} seconds. Try a smaller request or a faster model.");
            }
        }
        catch (OperationCanceledException) { error ??= "cancelled"; throw; }
        catch (FoundryLocalException ex)
        {
            error = ex.ErrorCode?.ToString() ?? "foundry-error";
            if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
            logger.LogError(ex, "Local inference failed for {Feature}", request.Feature);
            throw new AiUnavailableException("The local model failed while generating a reply. Try again, or restart local AI in Settings.", ex);
        }
        finally
        {
            _chatGate.Release();
            _ = RecordAsync(request.Feature, _chatName, (int)sw.ElapsedMilliseconds, error is null, error);
        }
    }

    private static string ReadText(Response response)
    {
        // Verified against SDK 2.5: a non-streaming reply arrives as an assistant MessageItem; streaming yields TextItems.
        var sb = new StringBuilder();
        foreach (var item in response)
        {
            using (item)
            {
                switch (item)
                {
                    case MessageItem { Role: MessageRole.Assistant } message:
                        if (message.IsSimpleText()) sb.Append(message.GetSimpleText());
                        else foreach (var part in message.Parts) if (part is TextItem { Type: TextItemType.Default } p) sb.Append(p.Text);
                        break;
                    case TextItem { Type: TextItemType.Default } text:
                        sb.Append(text.Text);
                        break;
                }
            }
        }
        return sb.ToString().Trim();
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct)
    {
        var model = _embed ?? throw new AiUnavailableException("The local embedding model is not available.");
        var sw = Stopwatch.StartNew();
        await _embedGate.WaitAsync(ct);
        try
        {
            using var session = new EmbeddingsSession(model);
            using var req = new Request();
            req.AddItem(new TextItem(text));
            using var resp = await session.ProcessRequestAsync(req, ct);
            using var item = resp.GetItem(0);
            return ((TensorItem)item).ToArray<float>();
        }
        catch (FoundryLocalException ex) when (!ct.IsCancellationRequested)
        {
            throw new AiUnavailableException("The local embedding model failed.", ex);
        }
        finally
        {
            _embedGate.Release();
            _ = RecordAsync("embed", _embedName, (int)sw.ElapsedMilliseconds, true, null);
        }
    }

    private IModel RequireChat()
    {
        IModel? chat;
        AiStatusDto status;
        lock (_gate) { chat = _state == AiState.Available ? _chat : null; }
        if (chat is not null) return chat;
        status = GetStatus();
        throw new AiUnavailableException(status.State switch
        {
            AiState.Initializing or AiState.ModelLoading => $"Local AI is still starting. {status.Message}",
            AiState.Error => $"Local AI could not start. {status.Message}",
            _ => "Local AI is not running. Start it from Settings.",
        });
    }

    // -------------------------------------------------------------- lifecycle

    private async Task UnloadAsync()
    {
        IModel? chat, embed;
        lock (_gate) { chat = _chat; embed = _embed; _chat = null; _embed = null; _chatName = null; _embedName = null; _embedNote = null; }
        foreach (var m in new[] { chat, embed }.Where(m => m is not null))
        {
            try { await m!.UnloadAsync(); } catch (Exception ex) { logger.LogDebug(ex, "Unload failed"); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _shutdown.Cancel();
        if (_initTask is not null) { try { await _initTask.WaitAsync(TimeSpan.FromSeconds(5)); } catch { /* shutting down */ } }
        await UnloadAsync();
        if (FoundryLocalManager.IsInitialized) { try { FoundryLocalManager.Instance.Shutdown(); } catch { /* best effort */ } }
    }

    private static string Friendly(Exception ex) => ex switch
    {
        FoundryLocalException { ErrorCode: FoundryLocalErrorCode.Network } => "Could not reach the Foundry Local model service to download the model. Check your internet connection and try again.",
        FoundryLocalException f => f.Message,
        DllNotFoundException or BadImageFormatException => "The Foundry Local runtime could not be loaded on this machine: " + ex.Message,
        _ => ex.Message,
    };

    private async Task RecordAsync(string feature, string? model, int ms, bool success, string? error)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            db.AIInteractions.Add(new AIInteraction { Feature = feature, Model = model, DurationMs = ms, Success = success, ErrorCode = error });
            await db.SaveChangesAsync();
        }
        catch (Exception ex) { logger.LogDebug(ex, "Could not record AI interaction"); }
    }
}
