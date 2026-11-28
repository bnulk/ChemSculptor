using ChemSculptor.Compute;
using ChemSculptor.Conversation;
using ChemSculptor.Domain;
using ChemSculptor.Reporting;
using ChemSculptor.Reporting.Domains;
using ChemSculptor.Reporting.Packaging;
using Microsoft.Extensions.DependencyInjection;

namespace ChemSculptor.Agent;

/// <summary>
/// 智能体相关服务的依赖注册。
/// </summary>
public static class AgentServiceRegistration
{
    /// <summary>把智能体、会话、计算执行所需服务注册到容器。</summary>
    public static IServiceCollection AddAgentServices(IServiceCollection services)
    {
        CalculationWorkspaceOptions workspaceOptions = CalculationWorkspaceOptions.CreateDefault();

        ServiceCollectionServiceExtensions.AddSingleton<CalculationWorkspaceOptions>(
            services,
            workspaceOptions);
        ServiceCollectionServiceExtensions.AddSingleton<ICalculationWorkspace, WorkspaceManager>(
            services);
        ServiceCollectionServiceExtensions.AddSingleton<
            ICalculationWorkflowEvidenceLedgerRepository,
            FileCalculationWorkflowEvidenceLedgerRepository>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            ICalculationWorkflowInventoryRepository,
            FileCalculationWorkflowInventoryRepository>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            ICalculationWorkflowCausalityRepository,
            FileCalculationWorkflowCausalityRepository>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            ICalculationWorkflowArtifactDiscoveryRepository,
            FileCalculationWorkflowArtifactDiscoveryRepository>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            ICalculationWorkflowArtifactManifestRepository,
            FileCalculationWorkflowArtifactManifestRepository>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            IReportEvidenceSnapshotBuilder,
            ReportEvidenceSnapshotBuilder>(services);
        foreach (IReportSectionProvider provider
            in DefaultReportSectionProviders.Create())
        {
            ServiceCollectionServiceExtensions.AddSingleton<
                IReportSectionProvider>(services, provider);
        }
        ServiceCollectionServiceExtensions.AddSingleton<
            IReportSectionComposer,
            ReportSectionComposer>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            IReportMarkdownRenderer,
            ReportMarkdownRenderer>(services);
        foreach (IReportDomainSectionProvider provider
            in DefaultReportDomainSectionProviders.Create())
        {
            ServiceCollectionServiceExtensions.AddSingleton<
                IReportDomainSectionProvider>(services, provider);
        }
        ServiceCollectionServiceExtensions.AddSingleton<
            IReportDomainSectionComposer,
            ReportDomainSectionComposer>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            IReportPackageAssembler,
            ReportPackageAssembler>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            IScientificWorkflowInventoryService,
            ScientificWorkflowInventoryService>(services);
        ServiceCollectionServiceExtensions.AddSingleton<ITaskInterpreter, RuleBasedTaskInterpreter>(
            services);
        ServiceCollectionServiceExtensions.AddSingleton<IConversationRepository, InMemoryConversationRepository>(
            services);
        ServiceCollectionServiceExtensions.AddSingleton<IConversationService, ConversationService>(
            services);
        ServiceCollectionServiceExtensions.AddSingleton<
            CalculationParameterResolver>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            ICalculationParameterExtractor,
            RuleBasedCalculationParameterExtractor>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            CalculationParameterConversationService>(services);
        ServiceCollectionServiceExtensions.AddSingleton<ICalculationRepository, FileCalculationRepository>(
            services);
        ServiceCollectionServiceExtensions.AddSingleton<ISkillInvoker, SkillJsonInvoker>(
            services);
        ServiceCollectionServiceExtensions.AddSingleton<
            ISinglePointWorkflowEngine,
            SinglePointWorkflowEngine>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            ISinglePointCalculationService,
            SinglePointCalculationService>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            IOptimizationCalculationService,
            OptimizationCalculationService>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            IOptimizationFrequencyCalculationService,
            OptimizationFrequencyCalculationService>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            ITddftCalculationService,
            TddftCalculationService>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            IAbsorptionSpectrumRecoveryFramework,
            NoOpAbsorptionSpectrumRecoveryFramework>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            IAbsorptionSpectrumWorkflowService,
            AbsorptionSpectrumWorkflowService>(services);
        ServiceCollectionServiceExtensions.AddSingleton<
            INtoWorkflowService,
            NtoWorkflowService>(services);
        ServiceCollectionServiceExtensions.AddSingleton<ICalculationQueryService, CalculationQueryService>(
            services);
        ServiceCollectionServiceExtensions.AddSingleton<IAgentService, AgentService>(
            services);

        return services;
    }
}
