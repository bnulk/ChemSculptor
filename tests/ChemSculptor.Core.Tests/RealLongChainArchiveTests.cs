using System.Security.Cryptography;
using System.Text;
using ChemSculptor.Agent;
using ChemSculptor.Anomaly.Abstractions;
using ChemSculptor.Anomaly.Registry;
using ChemSculptor.Anomaly.Storage;
using ChemSculptor.Compute;
using ChemSculptor.Compute.Local;
using ChemSculptor.Core;
using ChemSculptor.Domain;
using ChemSculptor.InputProcessor;
using ChemSculptor.InputProcessor.GeometryIntake;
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
/// 真实 Gaussian 长流程：优化频率 → TDDFT → NTO → 完整成果包。
/// 默认不运行，设置 CHEMSCULPTOR_RUN_REAL_GAUSSIAN=1。
/// </summary>
public class RealLongChainArchiveTests
{
    /// <summary>真实链路生成的包必须包含所有历史作业和文件。</summary>
    [Fact]
    public async Task RunsRealLongChainAndAssemblesArchive()
    {
        if (!IsRealGaussianRunEnabled()
            || !File.Exists(@"C:\G16W\g16.exe"))
        {
            return;
        }

        string root = CreateTemporaryRoot();
        string rootWorkflowId =
            "workflow-real-chain-" + Guid.NewGuid().ToString("N");
        Console.WriteLine("Real long chain root: " + root);

        try
        {
            CalculationWorkspaceOptions workspaceOptions =
                new CalculationWorkspaceOptions
                {
                    RootDirectory = root
                };
            ScientificDataRepositoryOptions scientificOptions =
                new ScientificDataRepositoryOptions
                {
                    RootDirectory = Path.Combine(root, "scientific-data")
                };

            ServiceCollection services = new ServiceCollection();
            ServiceCollectionServiceExtensions.AddSingleton<
                IEventBus, InMemoryEventBus>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                ISkillRegistry, SkillRegistry>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IWorkflowRepository, InMemoryWorkflowRepository>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IRuleEngine, AllowAllRuleEngine>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IValidationGate, PassThroughValidationGate>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                ICaseMemory, InMemoryCaseMemory>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IAnomalyRepository, FileAnomalyRepository>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                IAnomalyProviderRegistry, AnomalyProviderRegistry>(services);
            ServiceCollectionServiceExtensions.AddSingleton<
                WorkflowEngine>(services);
            CommonSkillServiceRegistration.AddCommonSkills(services);
            GaussianSkillServiceRegistration.AddGaussianSkills(services);
            LocalComputeServiceRegistration.AddLocalComputeServices(services);
            AgentServiceRegistration.AddAgentServices(services);
            ScientificDataExtractionServiceRegistration
                .AddScientificDataExtraction(services, scientificOptions);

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
                services, workspaceOptions);
            ServiceCollectionServiceExtensions.AddSingleton<
                ICalculationWorkspace, WorkspaceManager>(services);

            ServiceProviderOptions providerOptions =
                new ServiceProviderOptions
                {
                    ValidateOnBuild = false,
                    ValidateScopes = false
                };
            using ServiceProvider provider =
                services.BuildServiceProvider(providerOptions);

            ISkillRegistry skillRegistry =
                ServiceProviderServiceExtensions
                    .GetRequiredService<ISkillRegistry>(provider);
            foreach (ISkill skill
                in ServiceProviderServiceExtensions
                    .GetServices<ISkill>(provider))
            {
                await skillRegistry.RegisterAsync(skill);
            }

            ICalculationWorkspace workspace =
                ServiceProviderServiceExtensions
                    .GetRequiredService<ICalculationWorkspace>(provider);
            ICalculationRepository calculations =
                ServiceProviderServiceExtensions
                    .GetRequiredService<ICalculationRepository>(provider);
            IQuantumProgramAdapterRegistry adapters =
                ServiceProviderServiceExtensions
                    .GetRequiredService<IQuantumProgramAdapterRegistry>(
                        provider);
            IScientificDataRepository scientificData =
                ServiceProviderServiceExtensions
                    .GetRequiredService<IScientificDataRepository>(provider);

            IOptimizationFrequencyCalculationService optFreqService =
                ServiceProviderServiceExtensions
                    .GetRequiredService<
                        IOptimizationFrequencyCalculationService>(provider);
            ITddftCalculationService tddftService =
                ServiceProviderServiceExtensions
                    .GetRequiredService<ITddftCalculationService>(provider);
            INtoWorkflowService ntoService =
                ServiceProviderServiceExtensions
                    .GetRequiredService<INtoWorkflowService>(provider);

            string waterCoordinates =
                "O 0.000000 0.000000 0.117300\n" +
                "H 0.000000 0.757200 -0.469200\n" +
                "H 0.000000 -0.757200 -0.469200";

            CalculationSpec optFreqSpec =
                CalculationDefaults.CreateDefaultOptimizationFrequency();
            optFreqSpec.Charge = 0;
            optFreqSpec.Multiplicity = 1;
            optFreqSpec.ExtraOptions[
                CalculationOptionKeys.OptimizationMaxCycles] = "20";
            optFreqSpec.ExtraOptions[
                CalculationOptionKeys.WavefunctionStabilityCheck] = "Check";

            OptimizationFrequencyRequest optFreqRequest =
                new OptimizationFrequencyRequest
                {
                    SessionId = "session-real-chain",
                    RootWorkflowId = rootWorkflowId,
                    Goal = "真实长链路优化频率",
                    CoordinateText = waterCoordinates,
                    ResolvedSpec = optFreqSpec
                };
            OptimizationFrequencySubmissionResult optFreq =
                await optFreqService.SubmitAsync(optFreqRequest);
            Assert.True(
                optFreq.Succeeded,
                string.IsNullOrWhiteSpace(optFreq.Error)
                    ? optFreq.Message
                    : optFreq.Error);
            Assert.NotNull(optFreq.Result);
            Assert.NotNull(optFreq.Result!.OptimizationResult);
            Assert.NotNull(optFreq.Result.FrequencyResult);
            Assert.True(optFreq.Result.OptimizationResult.NormalTermination);
            Assert.True(optFreq.Result.FrequencyResult.NormalTermination);

            CalculationJob optFreqJob = optFreq.Result.Job;
            Assert.False(string.IsNullOrWhiteSpace(optFreqJob.JobId));

            string optimizedCoordinates = FormatGeometry(
                optFreq.Result.OptimizationResult.FinalGeometry);
            Assert.False(string.IsNullOrWhiteSpace(optimizedCoordinates));

            CalculationSpec tddftSpec =
                CalculationDefaults.CreateDefaultTddftSinglePoint();
            tddftSpec.Charge = 0;
            tddftSpec.Multiplicity = 1;
            tddftSpec.ExtraOptions[
                CalculationOptionKeys.TddftStateCount] = "3";

            TddftCalculationRequest tddftRequest =
                new TddftCalculationRequest
                {
                    SessionId = "session-real-chain",
                    RootWorkflowId = rootWorkflowId,
                    Goal = "真实长链路 TDDFT",
                    CoordinateText = optimizedCoordinates,
                    ResolvedSpec = tddftSpec
                };
            TddftSubmissionResult tddft =
                await tddftService.SubmitAsync(tddftRequest);
            Assert.True(
                tddft.Succeeded,
                string.IsNullOrWhiteSpace(tddft.Error)
                    ? tddft.Message
                    : tddft.Error);
            Assert.NotNull(tddft.Job);
            Assert.NotNull(tddft.Result);
            Assert.NotEmpty(tddft.Result!.ExcitedStates);

            NtoRequest ntoRequest = new NtoRequest
            {
                SessionId = "session-real-chain",
                Goal = "真实长链路 NTO",
                SourceTddftJobId = tddft.Job!.JobId,
                SelectionMode = NtoSelectionMode.Default
            };
            NtoWorkflowResult nto =
                await ntoService.SubmitAsync(ntoRequest);
            Assert.True(nto.Succeeded, BuildNtoErrors(nto));
            Assert.Equal(NtoWorkflowStatus.Completed, nto.Status);
            Assert.NotEmpty(nto.SelectedStates);
            Assert.Equal(
                nto.SelectedStates.Count,
                nto.TransitionResults.Count);

            List<string> ntoJobIds = nto.TransitionResults
                .Select(item => item.JobId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            Assert.NotEmpty(ntoJobIds);

            List<CalculationJob> ntoJobs = new List<CalculationJob>();
            foreach (string ntoJobId in ntoJobIds)
            {
                CalculationJob? ntoJob = await calculations.GetJobAsync(
                    ntoJobId);
                if (ntoJob != null)
                {
                    ntoJobs.Add(ntoJob);
                }
            }

            Assert.NotEmpty(ntoJobs);

            FileCalculationWorkflowEvidenceLedgerRepository ledgerRepository =
                new FileCalculationWorkflowEvidenceLedgerRepository(workspace);
            CalculationWorkflowEvidenceLedger? ledger =
                await ledgerRepository.GetAsync(rootWorkflowId);
            Assert.NotNull(ledger);
            Assert.Equal(3, ledger!.Stages.Count);
            Assert.Contains(
                ledger.Stages,
                stage => stage.StageId
                    == CalculationWorkflowStageIds.OptimizationFrequency);
            Assert.Contains(
                ledger.Stages,
                stage => stage.StageId
                    == CalculationWorkflowStageIds.Tddft);
            Assert.Contains(
                ledger.Stages,
                stage => stage.StageId
                    == CalculationWorkflowStageIds.Nto);
            Assert.Contains(
                ledger.JobAttempts,
                attempt => attempt.CalculationJobId == optFreqJob.JobId);
            Assert.Contains(
                ledger.JobAttempts,
                attempt => attempt.CalculationJobId == tddft.Job!.JobId);
            foreach (string ntoJobId in ntoJobIds)
            {
                Assert.Contains(
                    ledger.JobAttempts,
                    attempt => attempt.CalculationJobId == ntoJobId);
            }

            FileCalculationWorkflowInventoryRepository inventoryRepository =
                new FileCalculationWorkflowInventoryRepository(workspace);
            FileCalculationWorkflowCausalityRepository causalityRepository =
                new FileCalculationWorkflowCausalityRepository(
                    workspace,
                    inventoryRepository);
            await causalityRepository.BuildAsync(rootWorkflowId);

            FileCalculationWorkflowArtifactDiscoveryRepository
                discoveryRepository =
                new FileCalculationWorkflowArtifactDiscoveryRepository(
                    workspace,
                    inventoryRepository,
                    adapters);
            CalculationWorkflowArtifactDiscoverySnapshot discovery =
                await discoveryRepository.DiscoverAsync(rootWorkflowId);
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
                BuildVerificationErrors(verification));

            ReportPackageScope scope =
                ReportPackageScope.CreateCalculationRunArchive(
                    rootWorkflowId);
            scope.CalculationConclusion =
                ReportCalculationConclusionStatus.Succeeded;
            ReportPackageRequest packageRequest =
                new ReportPackageRequest
                {
                    RequestId = "real-chain-package",
                    Scope = scope,
                    Profile = ReportPackageProfile.Archive,
                    RequestedAt = DateTimeOffset.UtcNow
                };
            ReportEvidenceSnapshotBuilder snapshotBuilder =
                new ReportEvidenceSnapshotBuilder(
                    calculations,
                    ledgerRepository,
                    causalityRepository,
                    manifestRepository,
                    scientificData);
            ReportEvidenceSnapshot snapshot =
                await snapshotBuilder.BuildAsync(packageRequest);
            ReportDocument genericDocument = new ReportSectionComposer(
                DefaultReportSectionProviders.Create())
                .Compose(snapshot);
            ReportDomainEvidenceSet domainEvidence =
                new ReportDomainEvidenceSet
                {
                    RootWorkflowId = rootWorkflowId
                };
            domainEvidence.Optimizations.Add(
                optFreq.Result.OptimizationResult);
            domainEvidence.Frequencies.Add(
                optFreq.Result.FrequencyResult);
            domainEvidence.TddftResults.Add(tddft.Result!);
            domainEvidence.NtoResults.Add(nto);
            ReportDocument document = new ReportDomainSectionComposer(
                DefaultReportDomainSectionProviders.Create())
                .Compose(
                    genericDocument,
                    snapshot,
                    domainEvidence);

            Assert.All(
                snapshot.Jobs,
                job =>
                {
                    Assert.NotNull(job.Result);
                    Assert.NotNull(job.Validation);
                    Assert.NotNull(job.ParameterAudit);
                });
            string[] scientificSectionTitles =
            {
                "各阶段结果",
                "几何优化",
                "振动分析",
                "TDDFT 激发态",
                "NTO 自然过渡轨道"
            };
            List<ReportDataRow> scientificRows = document.Sections
                .Where(section => scientificSectionTitles.Any(
                    title => section.Title.Contains(
                        title,
                        StringComparison.Ordinal)))
                .SelectMany(section => section.Blocks)
                .SelectMany(block => block.Rows)
                .Where(row => row.IsScientificValue)
                .ToList();
            Assert.NotEmpty(scientificRows);
            HashSet<string> knownJobIds = new HashSet<string>(
                ntoJobIds,
                StringComparer.Ordinal)
            {
                optFreqJob.JobId,
                tddft.Job!.JobId
            };
            Assert.All(
                scientificRows,
                row =>
                {
                    Assert.NotEmpty(row.EvidenceReferences);
                    Assert.All(
                        row.EvidenceReferences,
                        reference => Assert.False(
                            string.IsNullOrWhiteSpace(
                                reference.EvidenceId)));
                    Assert.Contains(
                        row.EvidenceReferences,
                        reference => knownJobIds.Any(
                            jobId => ReferenceMentionsJob(
                                reference,
                                jobId)));
                });
            List<string> referencedJobIds = scientificRows
                .SelectMany(row => row.EvidenceReferences)
                .SelectMany(reference => knownJobIds.Where(
                    jobId => ReferenceMentionsJob(
                        reference,
                        jobId)))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            Assert.NotEmpty(referencedJobIds);
            Assert.All(
                referencedJobIds,
                jobId => Assert.Contains(
                    manifest.Files,
                    file => file.CalculationJobId == jobId
                        && file.Status
                            == CalculationWorkflowArtifactManifestStatus
                                .VerifiedForAssembly));
            Assert.All(
                document.Sections
                    .SelectMany(section => section.Blocks)
                    .Where(block => block.IsScientificClaim),
                block => Assert.NotEmpty(block.EvidenceReferences));
            Assert.Contains(
                document.Sections,
                section => section.Title.Contains(
                    "几何优化",
                    StringComparison.Ordinal));
            Assert.Contains(
                document.Sections,
                section => section.Title.Contains(
                    "振动分析",
                    StringComparison.Ordinal));
            Assert.Contains(
                document.Sections,
                section => section.Title.Contains(
                    "TDDFT",
                    StringComparison.Ordinal));
            Assert.Contains(
                document.Sections,
                section => section.Title.Contains(
                    "NTO",
                    StringComparison.Ordinal));

            ReportPackageAssemblyResult assembly =
                await new ReportPackageAssembler(
                    new ReportMarkdownRenderer())
                .AssembleAsync(new ReportPackageAssemblyRequest
                {
                    Document = document,
                    Snapshot = snapshot,
                    DestinationDirectory = Path.Combine(root, "packages"),
                    PackageName = "real-long-chain",
                    OverwriteExisting = true,
                    CreateZip = true
                });

            Assert.True(assembly.Succeeded, BuildAssemblyErrors(assembly));
            Assert.NotNull(assembly.Manifest);
            Assert.True(File.Exists(assembly.ReportPath));
            Assert.True(File.Exists(assembly.ZipPath));
            Assert.True(File.Exists(assembly.ChecksumPath));

            ReportPackageManifest packageManifest = assembly.Manifest!;
            Assert.Contains(
                packageManifest.Files,
                file => file.Path.Contains(
                    optFreqJob.JobId,
                    StringComparison.Ordinal));
            Assert.Contains(
                packageManifest.Files,
                file => file.Path.Contains(
                    tddft.Job!.JobId,
                    StringComparison.Ordinal));
            foreach (string ntoJobId in ntoJobIds)
            {
                Assert.Contains(
                    packageManifest.Files,
                    file => file.Path.Contains(
                        ntoJobId,
                        StringComparison.Ordinal));
            }

            string reportText = await File.ReadAllTextAsync(
                assembly.ReportPath);
            Assert.Contains("job:", reportText);
            Assert.Contains(optFreqJob.JobId, reportText);
            Assert.Contains(tddft.Job!.JobId, reportText);
            Assert.Contains(ntoJobIds[0], reportText);

            Assert.All(
                packageManifest.Files,
                file => Assert.False(
                    string.IsNullOrWhiteSpace(file.Sha256)));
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
                        SHA256.HashData(
                            File.ReadAllBytes(packagePath)))
                    .ToLowerInvariant();
                Assert.Equal(file.Sha256, actualHash);
            }

            Console.WriteLine(
                "Real long chain package: " + assembly.PackageDirectory);
        }
        finally
        {
            if (!string.Equals(
                    Environment.GetEnvironmentVariable(
                        "CHEMSCULPTOR_KEEP_REAL_GAUSSIAN"),
                    "1",
                    StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static string FormatGeometry(CanonicalGeometry geometry)
    {
        StringBuilder builder = new StringBuilder();
        foreach (CanonicalAtom atom in geometry.Atoms
            .OrderBy(atom => atom.Index))
        {
            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            builder.Append(atom.Element);
            builder.Append(' ');
            builder.Append(atom.X.ToString(
                "F6",
                System.Globalization.CultureInfo.InvariantCulture));
            builder.Append(' ');
            builder.Append(atom.Y.ToString(
                "F6",
                System.Globalization.CultureInfo.InvariantCulture));
            builder.Append(' ');
            builder.Append(atom.Z.ToString(
                "F6",
                System.Globalization.CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static bool ReferenceMentionsJob(
        ReportEvidenceReference reference,
        string jobId)
    {
        return reference.EvidenceId.Contains(
                jobId,
                StringComparison.Ordinal)
            || reference.SourceId.Contains(
                jobId,
                StringComparison.Ordinal)
            || reference.ArtifactId.Contains(
                jobId,
                StringComparison.Ordinal)
            || reference.Location.Contains(
                jobId,
                StringComparison.Ordinal);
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
        return string.Join(
            "; ",
            manifest.Issues
                .Where(issue => issue.Severity
                    == CalculationWorkflowArtifactManifestIssueSeverity
                        .Error)
                .Select(issue =>
                    issue.Code + ": " + issue.Message
                    + " [" + issue.CalculationJobId + "/"
                    + issue.LogicalPath + "]"));
    }

    private static string BuildVerificationErrors(
        CalculationWorkflowArtifactManifestVerification verification)
    {
        return string.Join(
            "; ",
            verification.Issues
                .Where(issue => issue.Severity
                    == CalculationWorkflowArtifactManifestIssueSeverity
                        .Error)
                .Select(issue => issue.Code + ": " + issue.Message));
    }

    private static string BuildNtoErrors(NtoWorkflowResult result)
    {
        return string.Join(
            " ",
            result.TransitionResults
                .Where(item => !string.IsNullOrWhiteSpace(item.Error))
                .Select(item => item.Error));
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

    private static string CreateTemporaryRoot()
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "ChemSculptorTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}
