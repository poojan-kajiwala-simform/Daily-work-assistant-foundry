using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PersonalWorkAssistant.Application.Common;

namespace PersonalWorkAssistant.Application.AI.Retrieval;

public static class VectorMath
{
    public static float[] Normalize(float[] v)
    {
        double sum = 0;
        foreach (var x in v) sum += (double)x * x;
        var norm = Math.Sqrt(sum);
        if (norm < 1e-9) return v;
        var r = new float[v.Length];
        for (var i = 0; i < v.Length; i++) r[i] = (float)(v[i] / norm);
        return r;
    }

    public static byte[] ToBytes(float[] v)
    {
        var bytes = new byte[v.Length * 4];
        for (var i = 0; i < v.Length; i++) BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * 4), v[i]);
        return bytes;
    }

    public static float[] FromBytes(byte[] b)
    {
        var v = new float[b.Length / 4];
        for (var i = 0; i < v.Length; i++) v[i] = BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(i * 4));
        return v;
    }

    /// <summary>Dot product; equals cosine similarity when both vectors are L2-normalized.</summary>
    public static double Dot(float[] a, float[] b)
    {
        if (a.Length != b.Length) return 0;
        double s = 0;
        for (var i = 0; i < a.Length; i++) s += (double)a[i] * b[i];
        return s;
    }
}

/// <summary>A saved note or summary that matched a search.</summary>
public record RetrievalHit(string Type, int Id, string Title, DateOnly Date, string Text, double Score);

/// <summary>Mode is "semantic" (embeddings) or "keyword" (fallback when embeddings are unavailable or nothing is indexed).</summary>
public record RetrievalResult(IReadOnlyList<RetrievalHit> Hits, string Mode);

public interface IWorkKnowledgeRetrievalService
{
    Task<RetrievalResult> SearchAsync(string query, int topK, CancellationToken ct);
}

public interface IEmbeddingIndexer
{
    /// <summary>Embeds notes/summaries that have no (or an outdated) vector. Returns how many were indexed.</summary>
    Task<int> IndexPendingAsync(int limit, CancellationToken ct);
    Task<IndexStatusDto> GetStatusAsync(CancellationToken ct);
}

public record IndexStatusDto(int Indexed, int Pending, string? Model);

public partial class EmbeddingIndexer(IAppDbContext db, IEmbeddingService embeddings) : IEmbeddingIndexer
{
    public const int MaxEmbedChars = 4000;

    public async Task<int> IndexPendingAsync(int limit, CancellationToken ct)
    {
        if (!embeddings.IsAvailable || embeddings.ModelName is not { } model) return 0;
        var done = 0;

        var notes = await db.Notes.Where(n => n.Embedding == null || n.EmbeddingModel != model).OrderByDescending(n => n.NoteDate).Take(limit).ToListAsync(ct);
        foreach (var n in notes)
        {
            n.Embedding = VectorMath.ToBytes(VectorMath.Normalize(await embeddings.EmbedAsync(Clip(n.Content), ct)));
            n.EmbeddingModel = model;
            done++;
        }

        if (done < limit)
        {
            var daily = await db.DailySummaries.Where(s => s.Embedding == null || s.EmbeddingModel != model).Take(limit - done).ToListAsync(ct);
            foreach (var s in daily) { s.Embedding = VectorMath.ToBytes(VectorMath.Normalize(await embeddings.EmbedAsync(Clip(s.Content), ct))); s.EmbeddingModel = model; done++; }
        }
        if (done < limit)
        {
            var weekly = await db.WeeklySummaries.Where(s => s.Embedding == null || s.EmbeddingModel != model).Take(limit - done).ToListAsync(ct);
            foreach (var s in weekly) { s.Embedding = VectorMath.ToBytes(VectorMath.Normalize(await embeddings.EmbedAsync(Clip(s.Content), ct))); s.EmbeddingModel = model; done++; }
        }

        if (done > 0) await db.SaveChangesAsync(ct);
        return done;
    }

    public async Task<IndexStatusDto> GetStatusAsync(CancellationToken ct)
    {
        var model = embeddings.ModelName;
        var indexed = await db.Notes.CountAsync(n => n.Embedding != null && n.EmbeddingModel == model, ct)
                      + await db.DailySummaries.CountAsync(n => n.Embedding != null && n.EmbeddingModel == model, ct)
                      + await db.WeeklySummaries.CountAsync(n => n.Embedding != null && n.EmbeddingModel == model, ct);
        var total = await db.Notes.CountAsync(ct) + await db.DailySummaries.CountAsync(ct) + await db.WeeklySummaries.CountAsync(ct);
        return new IndexStatusDto(indexed, total - indexed, model);
    }

    private static string Clip(string s) => s.Length <= MaxEmbedChars ? s : s[..MaxEmbedChars];
}

public partial class WorkKnowledgeRetrievalService(IAppDbContext db, IEmbeddingService embeddings) : IWorkKnowledgeRetrievalService
{
    private const double MinScore = 0.30;

    [GeneratedRegex(@"[a-z0-9]{3,}")]
    private static partial Regex Term();

    private static readonly HashSet<string> Stop = new(
        ["the", "and", "what", "when", "did", "does", "about", "with", "for", "that", "this", "have", "has", "was", "were", "who", "how",
         "why", "which", "any", "all", "from", "into", "are", "our", "you", "your", "can", "tell", "show", "find", "notes", "note", "mention",
         "mentioned", "said", "write", "wrote", "written", "regarding"]);

    public async Task<RetrievalResult> SearchAsync(string query, int topK, CancellationToken ct)
    {
        if (embeddings.IsAvailable && embeddings.ModelName is { } model)
        {
            var q = VectorMath.Normalize(await embeddings.EmbedAsync(query, ct));
            var hits = new List<RetrievalHit>();

            foreach (var n in await db.Notes.AsNoTracking().Where(n => n.Embedding != null && n.EmbeddingModel == model).ToListAsync(ct))
                hits.Add(new RetrievalHit("note", n.Id, Title(n.Content), n.NoteDate, n.Content, VectorMath.Dot(q, VectorMath.FromBytes(n.Embedding!))));
            foreach (var s in await db.DailySummaries.AsNoTracking().Where(s => s.Embedding != null && s.EmbeddingModel == model).ToListAsync(ct))
                hits.Add(new RetrievalHit("summary", s.Id, $"Daily summary {s.Date:yyyy-MM-dd}", s.Date, s.Content, VectorMath.Dot(q, VectorMath.FromBytes(s.Embedding!))));
            foreach (var s in await db.WeeklySummaries.AsNoTracking().Where(s => s.Embedding != null && s.EmbeddingModel == model).ToListAsync(ct))
                hits.Add(new RetrievalHit("weekly", s.Id, $"Weekly report {s.WeekStart:yyyy-MM-dd}", s.WeekStart, s.Content, VectorMath.Dot(q, VectorMath.FromBytes(s.Embedding!))));

            if (hits.Count > 0)
            {
                var best = hits.Max(h => h.Score);
                var top = hits.Where(h => h.Score >= MinScore && h.Score >= best * 0.6).OrderByDescending(h => h.Score).Take(topK).ToList();
                if (top.Count > 0) return new RetrievalResult(top, "semantic");
            }
        }
        return new RetrievalResult(await KeywordAsync(query, topK, ct), "keyword");
    }

    private async Task<List<RetrievalHit>> KeywordAsync(string query, int topK, CancellationToken ct)
    {
        var terms = Term().Matches(query.ToLowerInvariant()).Select(m => m.Value).Where(t => !Stop.Contains(t)).Distinct().Take(6).ToList();
        if (terms.Count == 0) return [];

        var hits = new List<RetrievalHit>();
        foreach (var t in terms)
        {
            var p = Like.Contains(t);
            foreach (var n in await db.Notes.AsNoTracking().Where(n => EF.Functions.Like(n.Content, p, Like.Escape)).Take(50).ToListAsync(ct))
                hits.Add(new RetrievalHit("note", n.Id, Title(n.Content), n.NoteDate, n.Content, 1));
            foreach (var s in await db.DailySummaries.AsNoTracking().Where(s => EF.Functions.Like(s.Content, p, Like.Escape)).Take(20).ToListAsync(ct))
                hits.Add(new RetrievalHit("summary", s.Id, $"Daily summary {s.Date:yyyy-MM-dd}", s.Date, s.Content, 1));
            foreach (var s in await db.WeeklySummaries.AsNoTracking().Where(s => EF.Functions.Like(s.Content, p, Like.Escape)).Take(20).ToListAsync(ct))
                hits.Add(new RetrievalHit("weekly", s.Id, $"Weekly report {s.WeekStart:yyyy-MM-dd}", s.WeekStart, s.Content, 1));
        }
        // Score = number of distinct query terms matched.
        return hits.GroupBy(h => (h.Type, h.Id))
            .Select(g => g.First() with { Score = g.Count() })
            .OrderByDescending(h => h.Score).ThenByDescending(h => h.Date).Take(topK).ToList();
    }

    private static string Title(string content)
    {
        var first = content.Trim().Split('\n')[0].Trim();
        return first.Length <= 70 ? first : first[..70].TrimEnd() + "…";
    }
}
