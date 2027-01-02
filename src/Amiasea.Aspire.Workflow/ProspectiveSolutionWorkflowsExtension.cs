using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Amiasea.Aspire.Workflow.Contract;

namespace Amiasea.Aspire.Workflow;

public static class ProspectiveSolutionWorkflowsExtension
{
    public static IDistributedApplicationBuilder AddProspectiveSolutionWorkflows(
        this IDistributedApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var configuration = builder.Configuration;
        var parameters = new ProspectiveSolutionParameters(
            builder.AddParameter("GhcrUsername"),
            builder.AddParameter("GhcrPat", secret: true),
            builder.AddParameter("UamiResourceGroup"),
            builder.AddParameter("DbAdminUamiName"),
            builder.AddParameter("DbAdminObjectId"),
            builder.AddParameter("ApiUamiName"),
            builder.AddParameter("UiUamiName"));
        var engine = new WorkflowEngine(builder)
            .RegisterContext(parameters);
        engine.AddKeyedWorkflow<ProspectiveDataWorkflow, ProspectiveDataWorkflowOptions>(
            "prospective-data",
            options =>
            {
                options.Name = "prospective-data";
                options.DisplayName = "Prospective Data (ACA)";
                options.IsInteractive = false;
                options.MigrationImageTag =
                    configuration["Parameters:MigrationImageTag"] ?? "latest";
            });

        engine.AddWorkflow<ProspectiveSolutionWorkflow, ProspectiveSolutionWorkflowOptions>(options =>
        {
            options.Name = "prospective-solution";
            options.DisplayName = "Prospective Solution (ACA)";
            options.IsInteractive = false;
            options.ApiImageTag = configuration["Parameters:ApiImageTag"] ?? "latest";
            options.UiImageTag = configuration["Parameters:UiImageTag"] ?? "latest";
        })
        .WaitForWorkflow<ProspectiveDataWorkflow>("prospective-data");

        engine.Initialize(builder.Services);

        return builder;
    }
}

public sealed record ProspectiveSolutionParameters(
    IResourceBuilder<ParameterResource> GhcrUsername,
    IResourceBuilder<ParameterResource> GhcrPat,
    IResourceBuilder<ParameterResource> UamiResourceGroup,
    IResourceBuilder<ParameterResource> DbAdminUamiName,
    IResourceBuilder<ParameterResource> DbAdminObjectId,
    IResourceBuilder<ParameterResource> ApiUamiName,
    IResourceBuilder<ParameterResource> UiUamiName);
