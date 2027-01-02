using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Provisioning;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.Sql;
using Amiasea.Aspire.Workflow.Contract;

namespace Amiasea.Aspire.Workflow;

public sealed class ProspectiveDataWorkflowOptions : WorkflowOptions
{
    public string MigrationImage { get; set; } = "amiasea/ef-migrations-job";
    public string MigrationImageTag { get; set; } = "latest";
}

public sealed class ProspectiveDataWorkflow(ProspectiveSolutionParameters parameters)
    : WorkflowResource<ProspectiveDataWorkflowOptions>
{
    public IResourceBuilder<AzureSqlDatabaseResource> Database { get; private set; } = null!;

    public override void Configure()
    {
        Builder.AddAzureContainerAppEnvironment("prospective-aca-environment");

        var dbAdminIdentity = Builder.AddAzureUserAssignedIdentity("prospective-db-admin-uami")
            .PublishAsExisting(parameters.DbAdminUamiName, parameters.UamiResourceGroup);

        var sqlServer = Builder.AddAzureSqlServer("prospective-sql-server")
            .ConfigureInfrastructure(infra =>
            {
                var server = infra.GetProvisionableResources()
                    .OfType<SqlServer>()
                    .Single();

                server.Administrators = new ServerExternalAdministrator
                {
                    AdministratorType = SqlAdministratorType.ActiveDirectory,
                    IsAzureADOnlyAuthenticationEnabled = true,
                    Login = parameters.DbAdminUamiName.AsProvisioningParameter(infra),
                    Sid = parameters.DbAdminObjectId.AsProvisioningParameter(infra),
                    PrincipalType = SqlServerPrincipalType.Application
                };
            });

        Database = sqlServer.AddDatabase("prospective-appdb");

        Builder.AddContainer(
                "prospective-db-migrator",
                Options.MigrationImage,
                Options.MigrationImageTag)
            .WithImageRegistry("ghcr.io")
            .WithImagePullPolicy(ImagePullPolicy.Always)
            .WithAzureUserAssignedIdentity(dbAdminIdentity)
            .WithReference(Database)
            .WithEnvironment("SQL_CONNECTION_STRING", Database)
            .WithParentRelationship(this)
            .PublishAsAzureContainerAppJob((infra, job) =>
            {
                job.Configuration.TriggerType = ContainerAppJobTriggerType.Manual;
                job.Configuration.ReplicaTimeout = 1800;
                job.Configuration.ReplicaRetryLimit = 1;
                ConfigureGhcrAuth(infra, job, parameters.GhcrUsername, parameters.GhcrPat);
            });
    }

    protected override Task StartCoreAsync(CancellationToken cancellationToken) =>
        Task.CompletedTask;

    protected override Task StopCoreAsync(CancellationToken cancellationToken) =>
        Task.CompletedTask;

    private static void ConfigureGhcrAuth(
        AzureResourceInfrastructure infrastructure,
        ContainerAppJob job,
        IResourceBuilder<ParameterResource> username,
        IResourceBuilder<ParameterResource> pat)
    {
        const string secretName = "ghcr-pat";

        job.Configuration.Secrets.Add(new ContainerAppWritableSecret
        {
            Name = secretName,
            Value = pat.AsProvisioningParameter(infrastructure)
        });

        job.Configuration.Registries.Add(new ContainerAppRegistryCredentials
        {
            Server = "ghcr.io",
            Username = username.AsProvisioningParameter(infrastructure),
            PasswordSecretRef = secretName
        });
    }
}
