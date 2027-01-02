using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Provisioning;
using Azure.Provisioning.AppContainers;
using Amiasea.Aspire.Workflow.Contract;
using Microsoft.Extensions.DependencyInjection;

namespace Amiasea.Aspire.Workflow;

public sealed class ProspectiveSolutionWorkflowOptions : WorkflowOptions
{
    public string ApiImage { get; set; } = "amiasea/aspnetcore-host-api-release";
    public string UiImage { get; set; } = "amiasea/blazor-host-ui-release";
    public string ApiImageTag { get; set; } = "latest";
    public string UiImageTag { get; set; } = "latest";
}

public sealed class ProspectiveSolutionWorkflow(
    [FromKeyedServices("prospective-data")] ProspectiveDataWorkflow dataWorkflow,
    ProspectiveSolutionParameters parameters)
    : WorkflowResource<ProspectiveSolutionWorkflowOptions>
{
    public override void Configure()
    {
        var apiIdentity = Builder.AddAzureUserAssignedIdentity("prospective-api-uami")
            .PublishAsExisting(parameters.ApiUamiName, parameters.UamiResourceGroup);
        var uiIdentity = Builder.AddAzureUserAssignedIdentity("prospective-ui-uami")
            .PublishAsExisting(parameters.UiUamiName, parameters.UamiResourceGroup);

        var api = Builder.AddContainer(
                "prospective-api",
                Options.ApiImage,
                Options.ApiImageTag)
            .WithImageRegistry("ghcr.io")
            .WithImagePullPolicy(ImagePullPolicy.Always)
            .WithAzureUserAssignedIdentity(apiIdentity)
            .WithReference(dataWorkflow.Database)
            .WithEnvironment("ASPNETCORE_URLS", "http://+:8080")
            .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Production")
            .WithEnvironment("DataCore__ConnectionString", dataWorkflow.Database)
            .WithHttpEndpoint(targetPort: 8080, name: "http")
            .WithParentRelationship(this)
            .WithExplicitStart()
            .PublishAsAzureContainerApp((infra, app) =>
            {
                ConfigureGhcrAuth(infra, app, parameters.GhcrUsername, parameters.GhcrPat);
            });

        Builder.AddContainer(
                "prospective-ui",
                Options.UiImage,
                Options.UiImageTag)
            .WithImageRegistry("ghcr.io")
            .WithImagePullPolicy(ImagePullPolicy.Always)
            .WithAzureUserAssignedIdentity(uiIdentity)
            .WithEnvironment("ASPNETCORE_URLS", "http://+:8080")
            .WithEnvironment(
                "Api__GraphQlEndpoint",
                ReferenceExpression.Create($"{api.GetEndpoint("http")}/graphql"))
            .WithReference(api.GetEndpoint("http"))
            .WithHttpEndpoint(targetPort: 8080, name: "http")
            .WithExternalHttpEndpoints()
            .WithParentRelationship(this)
            .WithExplicitStart()
            .PublishAsAzureContainerApp((infra, app) =>
            {
                ConfigureGhcrAuth(infra, app, parameters.GhcrUsername, parameters.GhcrPat);
            });
    }

    protected override Task StartCoreAsync(CancellationToken cancellationToken) =>
        Task.CompletedTask;

    protected override Task StopCoreAsync(CancellationToken cancellationToken) =>
        Task.CompletedTask;

    private static void ConfigureGhcrAuth(
        AzureResourceInfrastructure infrastructure,
        ContainerApp app,
        IResourceBuilder<ParameterResource> username,
        IResourceBuilder<ParameterResource> pat)
    {
        const string secretName = "ghcr-pat";

        app.Configuration.Secrets.Add(new ContainerAppWritableSecret
        {
            Name = secretName,
            Value = pat.AsProvisioningParameter(infrastructure)
        });

        app.Configuration.Registries.Add(new ContainerAppRegistryCredentials
        {
            Server = "ghcr.io",
            Username = username.AsProvisioningParameter(infrastructure),
            PasswordSecretRef = secretName
        });
    }
}
