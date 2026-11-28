using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using PersonalWorkAssistant.Application.AI.Chat;
using PersonalWorkAssistant.Application.AI.Extraction;
using PersonalWorkAssistant.Application.AI.Facts;
using PersonalWorkAssistant.Application.AI.Prioritization;
using PersonalWorkAssistant.Application.AI.Retrieval;
using PersonalWorkAssistant.Application.AI.Summaries;
using PersonalWorkAssistant.Application.Health;

namespace PersonalWorkAssistant.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<HealthService>();
        services.AddScoped<IHealthService, HealthService>();

        // Core productivity
        services.AddScoped<Tasks.ITaskService, Tasks.TaskService>();
        services.AddScoped<Notes.INoteService, Notes.NoteService>();
        services.AddScoped<Blockers.IBlockerService, Blockers.BlockerService>();
        services.AddScoped<Dashboard.IDashboardService, Dashboard.DashboardService>();
        services.AddScoped<Lookups.ILookupService, Lookups.LookupService>();

        // AI features (all depend on ILocalAIService, implemented by Infrastructure)
        services.AddScoped<IWorkFactsService, WorkFactsService>();
        services.AddScoped<ITaskExtractionService, TaskExtractionService>();
        services.AddScoped<ITaskPrioritizationService, PrioritizationService>();
        services.AddScoped<ISummaryGenerationService, SummaryGenerationService>();
        services.AddScoped<ISummaryStore, SummaryStore>();
        services.AddScoped<IWorkKnowledgeRetrievalService, WorkKnowledgeRetrievalService>();
        services.AddScoped<IEmbeddingIndexer, EmbeddingIndexer>();
        services.AddScoped<IChatAssistantService, ChatAssistantService>();
        return services;
    }
}
