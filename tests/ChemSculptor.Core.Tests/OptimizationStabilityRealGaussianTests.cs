using ChemSculptor.Agent;
using ChemSculptor.Anomaly.Abstractions;
using ChemSculptor.Anomaly.Models;
using ChemSculptor.Anomaly.Registry;
using ChemSculptor.Anomaly.Storage;
using ChemSculptor.Compute;
using ChemSculptor.Compute.Local;
using ChemSculptor.Core;
using ChemSculptor.Domain;
using ChemSculptor.InputProcessor;
using ChemSculptor.Reporting;
using ChemSculptor.Reporting.Domains;
using ChemSculptor.Reporting.Packaging;
using ChemSculptor.ScientificData.Extraction;
using ChemSculptor.ScientificData.Storage;
using ChemSculptor.Skills.Common;
using ChemSculptor.Skills.Gaussian;
using Microsoft.Extensions.DependencyInjection;

namespace ChemSculptor.Core.Tests;

/// <summary>
/// 真实 Gaussian O2 波函数稳定性修正测试。
/// 默认不运行，设置 CHEMSCULPTOR_RUN_REAL_GAUSSIAN=1 后运行。
/// </summary>
public class OptimizationStabilityRealGaussianTests
{
    /// <summary>验证单重态 O2 会修正为三重态并完成稳定性复检。</summary>
    [Fact]
    public async Task CorrectsSingletOxygenToTriplet()
    {
        if (!IsRealGaussianRunEnabled()
            || !IsGaussianAvailable())
        {
            return;
        }

        string root = CreateTemporaryRoot();
        Console.WriteLine(
            "O2 stability real Gaussian root: " + root);

        try
        {
            CalculationWorkspaceOptions workspaceOptions =
                new CalculationWorkspaceOptions();
            workspaceOptions.RootDirectory = root;
            ScientificDataRepositoryOptions scientificOptions =
                new ScientificDataRepositoryOptions();
            scientificOptions.RootDirectory = Path.Combine(
                root,
                "scientific-data");

            ServiceCollection services =
                new ServiceCollection();
            ServiceCollectionServiceExtensions.AddSingleton<
                IEventBus,
                InMemoryEventBus>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                ISkillRegistry,
                SkillRegistry>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IWorkflowRepository,
                InMemoryWorkflowRepository>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IRuleEngine,
                AllowAllRuleEngine>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IValidationGate,
                PassThroughValidationGate>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                ICaseMemory,
                InMemoryCaseMemory>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IAnomalyRepository,
                FileAnomalyRepository>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IAnomalyProviderRegistry,
                AnomalyProviderRegistry>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                WorkflowEngine>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IGeometryTextParser,
                GeometryTextParser>(services);
            CommonSkillServiceRegistration.AddCommonSkills(services);
            GaussianSkillServiceRegistration.AddGaussianSkills(
                services);
            LocalComputeServiceRegistration.AddLocalComputeServices(
                services);
            AgentServiceRegistration.AddAgentServices(services);
            ScientificDataExtractionServiceRegistration
                .AddScientificDataExtraction(
                    services,
                    scientificOptions);

            for (int index = services.Count - 1;
                index >= 0;
                index--)
            {
                ServiceDescriptor descriptor = services[index];

                if (descriptor.ServiceType.IsInterface
                    && descriptor.ImplementationType
                        == descriptor.ServiceType)
                {
                    services.RemoveAt(index);
                }
            }

            ServiceCollectionServiceExtensions.AddSingleton(
                services,
                workspaceOptions);
            ServiceCollectionServiceExtensions.AddSingleton<
                ICalculationWorkspace,
                WorkspaceManager>(services);

            ServiceProviderOptions providerOptions =
                new ServiceProviderOptions();
            providerOptions.ValidateOnBuild = false;
            providerOptions.ValidateScopes = false;
            ServiceProvider provider =
                services.BuildServiceProvider(
                    providerOptions);
            ISkillRegistry skillRegistry =
                ServiceProviderServiceExtensions
                    .GetRequiredService<ISkillRegistry>(provider);
            IEnumerable<ISkill> registeredSkills =
                ServiceProviderServiceExtensions
                    .GetServices<ISkill>(provider);

            foreach (ISkill skill in registeredSkills)
            {
                await skillRegistry.RegisterAsync(skill);
            }

            IAnomalyProviderRegistry anomalyRegistry =
                ServiceProviderServiceExtensions
                    .GetRequiredService<IAnomalyProviderRegistry>(
                        provider);
            IEnumerable<IAnomalyCheck> registeredChecks =
                ServiceProviderServiceExtensions
                    .GetServices<IAnomalyCheck>(provider);

            foreach (IAnomalyCheck check in registeredChecks)
            {
                anomalyRegistry.RegisterCheck(check);
            }

            IEnumerable<IRecoveryJobProvider>
                recoveryJobProviders =
                    ServiceProviderServiceExtensions
                        .GetServices<IRecoveryJobProvider>(
                            provider);

            foreach (IRecoveryJobProvider recoveryProvider
                in recoveryJobProviders)
            {
                anomalyRegistry.RegisterRecoveryJobProvider(
                    recoveryProvider);
            }

            ICalculationWorkspace workspace =
                ServiceProviderServiceExtensions
                    .GetRequiredService<ICalculationWorkspace>(
                        provider);
            IOptimizationCalculationService optimizationService =
                ServiceProviderServiceExtensions
                    .GetRequiredService<
                        IOptimizationCalculationService>(provider);
            CalculationSpec spec =
                CalculationDefaults.CreateDefaultOptimization();
            spec.Charge = 0;
            spec.Multiplicity = 1;
            spec.ExtraOptions[
                CalculationOptionKeys.OptimizationMaxCycles] = "30";
            spec.ExtraOptions[
                CalculationOptionKeys.WavefunctionStabilityCheck] =
                "Check";

            OptimizationRequest request =
                new OptimizationRequest();
            request.SessionId = "session-o2-stability";
            request.Goal = "单重态 O2 稳定性修正";
            request.CoordinateText =
                "O -1.768141 -0.414902 -0.017717\n" +
                "O -2.929741 -0.414902 -0.017717";
            request.Charge = 0;
            request.Multiplicity = 1;
            request.ResolvedSpec = spec;

            OptimizationSubmissionResult result =
                await optimizationService.SubmitAsync(request);

            Assert.True(
                result.Succeeded,
                string.IsNullOrWhiteSpace(result.Error)
                    ? result.Message
                    : result.Error);
            Assert.NotNull(result.Result);
            Assert.Equal(3, result.Result!.Multiplicity);
            Assert.True(result.CorrectionCount > 0);
            Assert.Equal("Stable", result.WavefunctionStabilityStatus);
            Assert.False(string.IsNullOrWhiteSpace(
                result.FinalJobId));
            Assert.NotEqual(
                result.Job!.JobId,
                result.FinalJobId);

            string rootWorkflowId =
                result.Job.RootWorkflowId;
            ICalculationWorkflowEvidenceLedgerRepository
                ledgerRepository =
                ServiceProviderServiceExtensions
                    .GetRequiredService<
                        ICalculationWorkflowEvidenceLedgerRepository>(
                        provider);
            CalculationWorkflowEvidenceLedger? ledger =
                await ledgerRepository.GetAsync(rootWorkflowId);
            Assert.NotNull(ledger);
            Assert.Contains(
                ledger!.Stages,
                stage => stage.StageId
                    == CalculationWorkflowStageIds
                        .WavefunctionStability);
            Assert.Contains(
                ledger.Stages,
                stage => stage.StageId
                    == CalculationWorkflowStageIds
                        .StabilityCorrection);
            Assert.Contains(
                ledger.Stages,
                stage => stage.StageId
                    == CalculationWorkflowStageIds.Frequency);
            CalculationWorkflowJobAttemptEvidence correction =
                Assert.Single(
                    ledger.JobAttempts,
                    attempt => attempt.StageId
                        == CalculationWorkflowStageIds
                            .StabilityCorrection);
            Assert.Equal(
                result.Job.JobId,
                correction.ParentJobId);
            Assert.Equal(
                result.FinalJobId,
                correction.CalculationJobId);
            Assert.Equal(1, correction.AttemptNumber);
            Assert.False(string.IsNullOrWhiteSpace(
                correction.CorrectionPlanId));
            Assert.True(
                ledger.JobAttempts.Count >= 5,
                "稳定性修正历史没有完整保留。");

            FileCalculationWorkflowInventoryRepository
                inventoryRepository =
                new FileCalculationWorkflowInventoryRepository(
                    workspace);
            FileCalculationWorkflowCausalityRepository
                causalityRepository =
                new FileCalculationWorkflowCausalityRepository(
                    workspace,
                    inventoryRepository);
            CalculationWorkflowCausalityGraph causality =
                await causalityRepository.BuildAsync(
                    rootWorkflowId);
            Assert.Contains(
                causality.Edges,
                edge => edge.EdgeKind
                        == CalculationWorkflowCausalityEdgeKind
                            .JobRecoveryOfJob
                    && edge.FromNodeId
                        == "job:" + correction.CalculationJobId
                    && edge.ToNodeId
                        == "job:" + result.Job.JobId);

            IQuantumProgramAdapterRegistry adapters =
                ServiceProviderServiceExtensions
                    .GetRequiredService<
                        IQuantumProgramAdapterRegistry>(provider);
            ICalculationRepository calculations =
                ServiceProviderServiceExtensions
                    .GetRequiredService<ICalculationRepository>(
                        provider);
            IScientificDataRepository scientificData =
                ServiceProviderServiceExtensions
                    .GetRequiredService<IScientificDataRepository>(
                        provider);
            IAnomalyRepository anomalyRepository =
                ServiceProviderServiceExtensions
                    .GetRequiredService<IAnomalyRepository>(
                        provider);

            FileCalculationWorkflowArtifactDiscoveryRepository
                discoveryRepository =
                new FileCalculationWorkflowArtifactDiscoveryRepository(
                    workspace,
                    inventoryRepository,
                    adapters);
            CalculationWorkflowArtifactDiscoverySnapshot discovery =
                await discoveryRepository.DiscoverAsync(
                    rootWorkflowId);
            Assert.True(
                discovery.Summary.IsComplete,
                BuildDiscoveryErrors(discovery));

            FileCalculationWorkflowArtifactManifestRepository
                manifestRepository =
                new FileCalculationWorkflowArtifactManifestRepository(
                    workspace,
                    discoveryRepository);
            CalculationWorkflowArtifactManifest manifest =
                await manifestRepository.BuildAsync(rootWorkflowId);
            Assert.True(
                manifest.Summary.IsComplete,
                BuildManifestErrors(manifest));
            CalculationWorkflowArtifactManifestVerification verification =
                await manifestRepository.VerifyAsync(rootWorkflowId);
            Assert.True(
                verification.IsValid,
                BuildManifestErrors(verification.Issues));

            ReportPackageScope scope =
                ReportPackageScope.CreateCalculationRunArchive(
                    rootWorkflowId);
            scope.CalculationConclusion =
                ReportCalculationConclusionStatus.Succeeded;
            ReportEvidenceSnapshot snapshot =
                await new ReportEvidenceSnapshotBuilder(
                    calculations,
                    ledgerRepository,
                    causalityRepository,
                    manifestRepository,
                    scientificData)
                .BuildAsync(new ReportPackageRequest
                {
                    RequestId = "real-o2-stability-package",
                    Scope = scope,
                    Profile = ReportPackageProfile.Archive,
                    RequestedAt = DateTimeOffset.UtcNow
                });
            ReportDocument genericDocument =
                new ReportSectionComposer(
                    DefaultReportSectionProviders.Create())
                .Compose(snapshot);

            ReportDomainEvidenceSet domainEvidence =
                new ReportDomainEvidenceSet
                {
                    RootWorkflowId = rootWorkflowId
                };
            domainEvidence.Optimizations.Add(result.Result!);
            if (result.FrequencyResult != null)
            {
                domainEvidence.Frequencies.Add(
                    result.FrequencyResult);
            }

            HashSet<string> stabilityEvidenceKeys =
                new HashSet<string>(StringComparer.Ordinal);
            List<string> anomalyJobIds = new List<string>
            {
                result.Job.JobId,
                correction.CalculationJobId
            };
            foreach (string anomalyJobId in anomalyJobIds)
            {
                IReadOnlyList<AnomalyRecord> records =
                    await anomalyRepository.ListByJobAsync(
                        anomalyJobId,
                        CancellationToken.None);
                foreach (AnomalyRecord record in records)
                {
                    foreach (AnomalyCheckResult check
                        in record.Checks.Where(check =>
                            check.WavefunctionStability != null))
                    {
                        string stabilityJobId =
                            string.IsNullOrWhiteSpace(
                                check.AuxiliaryJobId)
                                ? record.JobId
                                : check.AuxiliaryJobId;
                        string key = stabilityJobId
                            + "|"
                            + check.WavefunctionStability!.Summary;
                        if (!stabilityEvidenceKeys.Add(key))
                        {
                            continue;
                        }

                        domainEvidence.StabilityChecks.Add(
                            new ReportStabilityEvidence
                            {
                                JobId = stabilityJobId,
                                StageId =
                                    CalculationWorkflowStageIds
                                        .WavefunctionStability,
                                Result =
                                    check.WavefunctionStability!
                            });
                    }
                }
            }

            Assert.NotEmpty(domainEvidence.StabilityChecks);
            ReportDocument document =
                new ReportDomainSectionComposer(
                    DefaultReportDomainSectionProviders.Create())
                .Compose(
                    genericDocument,
                    snapshot,
                    domainEvidence);
            ReportPackageAssemblyResult assembly =
                await new ReportPackageAssembler(
                    new ReportMarkdownRenderer())
                .AssembleAsync(new ReportPackageAssemblyRequest
                {
                    Document = document,
                    Snapshot = snapshot,
                    DestinationDirectory = Path.Combine(
                        root,
                        "packages"),
                    PackageName = "real-o2-stability",
                    OverwriteExisting = true,
                    CreateZip = true
                });
            Assert.True(
                assembly.Succeeded,
                BuildAssemblyErrors(assembly));
            Assert.NotNull(assembly.Manifest);
            Assert.True(File.Exists(assembly.ReportPath));
            Assert.True(File.Exists(assembly.ZipPath));
            Assert.True(File.Exists(assembly.ChecksumPath));

            ReportPackageManifest packageManifest =
                assembly.Manifest!;
            foreach (CalculationWorkflowJobAttemptEvidence attempt
                in ledger.JobAttempts)
            {
                Assert.Contains(
                    packageManifest.Files,
                    file => file.Path.Contains(
                        attempt.CalculationJobId,
                        StringComparison.Ordinal));
            }

            string reportText = await File.ReadAllTextAsync(
                assembly.ReportPath);
            Assert.Contains("波函数稳定性", reportText);
            Assert.Contains("Unstable", reportText);
            Assert.Contains("Stable", reportText);
            Assert.Contains(correction.CalculationJobId, reportText);
            Assert.Contains(
                correction.ParentJobId,
                reportText);
            foreach (CalculationWorkflowArtifactManifestEntry file
                in manifest.Files.Where(file => file.Status
                    == CalculationWorkflowArtifactManifestStatus
                        .VerifiedForAssembly))
            {
                string packagePath = Path.Combine(
                    assembly.PackageDirectory,
                    file.PackagePath.Replace(
                        '/',
                        Path.DirectorySeparatorChar));
                Assert.True(
                    File.Exists(packagePath),
                    "Package file missing: " + file.PackagePath);
                Assert.Equal(
                    file.Length,
                    new FileInfo(packagePath).Length);
                string actualHash = Convert.ToHexString(
                        System.Security.Cryptography.SHA256.HashData(
                            File.ReadAllBytes(packagePath)))
                    .ToLowerInvariant();
                Assert.Equal(file.Sha256, actualHash);
            }

            Console.WriteLine(
                "Real O2 stability package: "
                + assembly.PackageDirectory);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    private static string BuildDiscoveryErrors(
        CalculationWorkflowArtifactDiscoverySnapshot snapshot)
    {
        return string.Join(
            "; ",
            snapshot.Issues
                .Where(issue => issue.Severity
                    == CalculationWorkflowArtifactDiscoveryIssueSeverity
                        .Error)
                .Select(issue =>
                    issue.Code + ": " + issue.Message
                    + " [" + issue.JobId + "/"
                    + issue.LogicalPath + "]"));
    }

    private static string BuildManifestErrors(
        CalculationWorkflowArtifactManifest manifest)
    {
        return BuildManifestErrors(manifest.Issues);
    }

    private static string BuildManifestErrors(
        IEnumerable<CalculationWorkflowArtifactManifestIssue> issues)
    {
        return string.Join(
            "; ",
            issues
                .Where(issue => issue.Severity
                    == CalculationWorkflowArtifactManifestIssueSeverity
                        .Error)
                .Select(issue =>
                    issue.Code + ": " + issue.Message
                    + " [" + issue.CalculationJobId + "/"
                    + issue.LogicalPath + "]"));
    }

    private static string BuildAssemblyErrors(
        ReportPackageAssemblyResult result)
    {
        return string.Join(
            "\n",
            result.Issues.Select(issue =>
                issue.Code + ": " + issue.Message));
    }

    private static bool IsRealGaussianRunEnabled()
    {
        return string.Equals(
            Environment.GetEnvironmentVariable(
                "CHEMSCULPTOR_RUN_REAL_GAUSSIAN"),
            "1",
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsGaussianAvailable()
    {
        return File.Exists(@"C:\G16W\g16.exe");
    }

    private static string CreateTemporaryRoot()
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "ChemSculptorTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteTemporaryRoot(string root)
    {
        if (string.Equals(
            Environment.GetEnvironmentVariable(
                "CHEMSCULPTOR_KEEP_REAL_GAUSSIAN"),
            "1",
            StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }
}
