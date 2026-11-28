using System.Security.Cryptography;
using System.Text;
using ChemSculptor.Compute;
using ChemSculptor.Reporting;
using ChemSculptor.Reporting.Packaging;
using ChemSculptor.ScientificData.Models;
using ChemSculptor.ScientificData.Storage;

namespace ChemSculptor.Core.Tests;

/// <summary>全过程成果包完整测试矩阵。</summary>
public class CalculationRunArchiveMatrixTests
{
    private static readonly DateTimeOffset At =
        new DateTimeOffset(2026, 11, 29, 1, 0, 0, TimeSpan.Zero);

    /// <summary>单点包只能包含一个作业，不能混入另一个根工作流。</summary>
    [Fact]
    public async Task SinglePointPackageHasOneJobAndNoOtherRootWorkflow()
    {
        using MatrixFixture fixture = new MatrixFixture();
        fixture.AddRoot(CreateSinglePointRoot("root-sp", "sp-a"));
        fixture.AddRoot(CreateSinglePointRoot("root-other", "sp-b"));

        MatrixPackage package = await fixture.BuildPackageAsync(
            "root-sp",
            "result-root-sp");

        Assert.Equal(ReportPackageStatus.Complete, package.Result.Status);
        Assert.Single(package.Snapshot.Jobs);
        Assert.Equal("sp-a", package.Snapshot.Jobs[0].JobId);
        Assert.Contains(
            package.Manifest!.Files,
            file => file.Path.Contains("sp-a", StringComparison.Ordinal));
        Assert.DoesNotContain(
            package.Manifest.Files,
            file => file.Path.Contains("sp-b", StringComparison.Ordinal));
        Assert.DoesNotContain(
            package.Snapshot.Jobs,
            job => job.JobId == "sp-b");
    }

    /// <summary>吸收光谱包必须包含优化和 TDDFT 多个历史作业。</summary>
    [Fact]
    public async Task AbsorptionSpectrumPackageContainsMultipleHistoryJobs()
    {
        using MatrixFixture fixture = new MatrixFixture();
        fixture.AddRoot(CreateAbsorptionRoot("root-abs"));
        fixture.AddRoot(CreateSinglePointRoot("root-other", "sp-b"));

        MatrixPackage package = await fixture.BuildPackageAsync(
            "root-abs",
            "result-root-abs");

        Assert.Equal(ReportPackageStatus.Complete, package.Result.Status);
        Assert.True(package.Snapshot.Jobs.Count >= 2);
        Assert.Contains(
            package.Snapshot.Jobs,
            job => job.JobId == "opt-abs");
        Assert.Contains(
            package.Snapshot.Jobs,
            job => job.JobId == "tddft-abs");
        Assert.Contains(
            package.Manifest!.Files,
            file => file.Path.Contains("opt-abs", StringComparison.Ordinal));
        Assert.Contains(
            package.Manifest.Files,
            file => file.Path.Contains("tddft-abs", StringComparison.Ordinal));
        Assert.DoesNotContain(
            package.Manifest.Files,
            file => file.Path.Contains("sp-b", StringComparison.Ordinal));
    }

    /// <summary>失败、稳定性修正、优化频率和多状态 NTO 历史都要保留。</summary>
    [Fact]
    public async Task FailedRecoveryOptFreqAndMultiStateNtoJobsAreRetained()
    {
        using MatrixFixture fixture = new MatrixFixture();
        fixture.AddRoot(CreateComplexRoot("root-complex"));

        MatrixPackage package = await fixture.BuildPackageAsync(
            "root-complex",
            "result-root-complex");

        Assert.Equal(ReportPackageStatus.Complete, package.Result.Status);
        string[] expectedJobs =
        {
            "opt-failed", "stab-recovery", "opt-freq", "nto-state-1", "nto-state-2"
        };
        foreach (string jobId in expectedJobs)
        {
            Assert.Contains(
                package.Snapshot.Jobs,
                job => job.JobId == jobId);
            Assert.Contains(
                package.Manifest!.Files,
                file => file.Path.Contains(jobId, StringComparison.Ordinal));
        }

        ReportJobEvidence failed = Assert.Single(
            package.Snapshot.Jobs,
            job => job.JobId == "opt-failed");
        Assert.Equal(CalculationJobState.Failed, failed.Job?.State);
        ReportJobEvidence recovery = Assert.Single(
            package.Snapshot.Jobs,
            job => job.JobId == "stab-recovery");
        Assert.Equal("opt-failed", recovery.ParentJobId);
    }

    /// <summary>缺失必要文件必须使包组装失败且不留下正式包。</summary>
    [Fact]
    public async Task MissingRequiredFilePreventsCompletedPackage()
    {
        using MatrixFixture fixture = new MatrixFixture();
        fixture.AddRoot(CreateMissingFileRoot("root-missing"));

        MatrixPackage package = await fixture.BuildPackageAsync(
            "root-missing",
            "result-root-missing");

        Assert.False(package.Result.Succeeded);
        Assert.Contains(
            package.Result.Issues,
            issue => issue.Code
                == ReportPackageAssemblyIssueCodes.RequiredArtifactNotVerified);
        Assert.False(Directory.Exists(package.Result.PackageDirectory));
    }

    /// <summary>服务重启后，同一持久化证据应重建相同快照和包文件集合。</summary>
    [Fact]
    public async Task ServiceRestartRebuildsEquivalentSnapshotAndPackage()
    {
        using MatrixFixture first = new MatrixFixture();
        first.AddRoot(CreateAbsorptionRoot("root-restart"));
        MatrixPackage firstPackage = await first.BuildPackageAsync(
            "root-restart",
            "result-root-restart");

        using MatrixFixture second = first.CreateRestartedFixture();
        MatrixPackage secondPackage = await second.BuildPackageAsync(
            "root-restart",
            "result-root-restart",
            overwrite: true);

        Assert.Equal(
            firstPackage.Snapshot.SnapshotSha256,
            secondPackage.Snapshot.SnapshotSha256);
        Assert.Equal(
            firstPackage.Manifest!.Files.Select(file => file.Path),
            secondPackage.Manifest!.Files.Select(file => file.Path));
    }

    /// <summary>重复保存应替换同一正式包，并且仍然只包含原根工作流。</summary>
    [Fact]
    public async Task RepeatedSaveOverwritesSameRootPackage()
    {
        using MatrixFixture fixture = new MatrixFixture();
        fixture.AddRoot(CreateSinglePointRoot("root-save", "sp-save"));
        fixture.AddRoot(CreateSinglePointRoot("root-other", "sp-other"));

        MatrixPackage first = await fixture.BuildPackageAsync(
            "root-save",
            "result-root-save");
        MatrixPackage second = await fixture.BuildPackageAsync(
            "root-save",
            "result-root-save",
            overwrite: true);

        Assert.True(first.Result.Succeeded);
        Assert.True(second.Result.Succeeded);
        Assert.Equal(
            first.Result.PackageDirectory,
            second.Result.PackageDirectory);
        Assert.DoesNotContain(
            second.Manifest!.Files,
            file => file.Path.Contains("sp-other", StringComparison.Ordinal));
    }

    private static RootDefinition CreateSinglePointRoot(
        string rootId,
        string jobId)
    {
        RootDefinition root = new RootDefinition
        {
            RootWorkflowId = rootId,
            ResultId = "result-" + rootId,
            Stages = new List<string>
            {
                CalculationWorkflowStageIds.SinglePoint
            }
        };
        root.Jobs.Add(new JobDefinition
        {
            JobId = jobId,
            StageId = CalculationWorkflowStageIds.SinglePoint,
            TaskType = CalculationTaskType.SinglePoint,
            State = CalculationJobState.Parsed,
            Files =
            {
                new FileDefinition
                {
                    LogicalPath = "run/output.log",
                    Content = "single point " + jobId
                }
            }
        });
        return root;
    }

    private static RootDefinition CreateAbsorptionRoot(string rootId)
    {
        RootDefinition root = new RootDefinition
        {
            RootWorkflowId = rootId,
            ResultId = "result-" + rootId,
            Stages = new List<string>
            {
                CalculationWorkflowStageIds.Optimization,
                CalculationWorkflowStageIds.Tddft
            }
        };
        root.Jobs.Add(new JobDefinition
        {
            JobId = "opt-abs",
            StageId = CalculationWorkflowStageIds.Optimization,
            TaskType = CalculationTaskType.Optimization,
            State = CalculationJobState.Parsed,
            Files =
            {
                new FileDefinition
                {
                    LogicalPath = "run/opt.log",
                    Content = "optimization history"
                }
            }
        });
        root.Jobs.Add(new JobDefinition
        {
            JobId = "tddft-abs",
            StageId = CalculationWorkflowStageIds.Tddft,
            TaskType = CalculationTaskType.TdDft,
            State = CalculationJobState.Parsed,
            Files =
            {
                new FileDefinition
                {
                    LogicalPath = "run/tddft.log",
                    Content = "tddft history"
                }
            }
        });
        return root;
    }

    private static RootDefinition CreateComplexRoot(string rootId)
    {
        RootDefinition root = new RootDefinition
        {
            RootWorkflowId = rootId,
            ResultId = "result-" + rootId,
            Stages = new List<string>
            {
                CalculationWorkflowStageIds.Optimization,
                CalculationWorkflowStageIds.WavefunctionStability,
                CalculationWorkflowStageIds.Frequency,
                CalculationWorkflowStageIds.Nto
            }
        };
        root.Jobs.Add(new JobDefinition
        {
            JobId = "opt-failed",
            StageId = CalculationWorkflowStageIds.Optimization,
            TaskType = CalculationTaskType.Optimization,
            State = CalculationJobState.Failed,
            Files =
            {
                new FileDefinition
                {
                    LogicalPath = "run/opt-failed.log",
                    Content = "failed optimization"
                }
            }
        });
        root.Jobs.Add(new JobDefinition
        {
            JobId = "stab-recovery",
            StageId = CalculationWorkflowStageIds.WavefunctionStability,
            TaskType = CalculationTaskType.Optimization,
            State = CalculationJobState.Parsed,
            ParentJobId = "opt-failed",
            CorrectionPlanId = "plan-stability",
            AttemptNumber = 1,
            Files =
            {
                new FileDefinition
                {
                    LogicalPath = "run/stability.log",
                    Content = "stability correction"
                }
            }
        });
        root.Jobs.Add(new JobDefinition
        {
            JobId = "opt-freq",
            StageId = CalculationWorkflowStageIds.Frequency,
            TaskType = CalculationTaskType.OptimizationFrequency,
            State = CalculationJobState.Parsed,
            Files =
            {
                new FileDefinition
                {
                    LogicalPath = "run/frequency.log",
                    Content = "optimization frequency"
                }
            }
        });
        root.Jobs.Add(new JobDefinition
        {
            JobId = "nto-state-1",
            StageId = CalculationWorkflowStageIds.Nto,
            TaskType = CalculationTaskType.Nto,
            State = CalculationJobState.Parsed,
            ParentJobId = string.Empty,
            AttemptNumber = 0,
            Files =
            {
                new FileDefinition
                {
                    LogicalPath = "run/nto-1.log",
                    Content = "nto state 1"
                }
            }
        });
        root.Jobs.Add(new JobDefinition
        {
            JobId = "nto-state-2",
            StageId = CalculationWorkflowStageIds.Nto,
            TaskType = CalculationTaskType.Nto,
            State = CalculationJobState.Parsed,
            ParentJobId = string.Empty,
            AttemptNumber = 0,
            Files =
            {
                new FileDefinition
                {
                    LogicalPath = "run/nto-2.log",
                    Content = "nto state 2"
                }
            }
        });
        return root;
    }

    private static RootDefinition CreateMissingFileRoot(string rootId)
    {
        RootDefinition root = CreateSinglePointRoot(rootId, "sp-missing");
        root.Jobs[0].Files.Add(new FileDefinition
        {
            LogicalPath = "run/missing.log",
            Content = string.Empty,
            Status = CalculationWorkflowArtifactManifestStatus.Missing
        });
        return root;
    }

    private sealed class MatrixFixture : IDisposable
    {
        private readonly bool _ownsRoot;
        private readonly List<RootDefinition> _roots =
            new List<RootDefinition>();

        public MatrixFixture(string? rootDirectory = null, bool ownsRoot = true)
        {
            _ownsRoot = ownsRoot;
            RootDirectory = rootDirectory ?? Path.Combine(
                Path.GetTempPath(),
                "chemsculptor-matrix-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(RootDirectory);
            JobsDirectory = Path.Combine(RootDirectory, "jobs");
            PackagesDirectory = Path.Combine(RootDirectory, "packages");
            Directory.CreateDirectory(JobsDirectory);
            Directory.CreateDirectory(PackagesDirectory);
        }

        public string RootDirectory { get; }

        public string JobsDirectory { get; }

        public string PackagesDirectory { get; }

        public FakeCalculationRepository Calculations { get; } = new();

        public FakeLedgerRepository Ledgers { get; } = new();

        public FakeCausalityRepository Causality { get; } = new();

        public FakeManifestRepository Manifests { get; } = new();

        public FakeScientificDataRepository ScientificData { get; } = new();

        public void AddRoot(RootDefinition root)
        {
            _roots.Add(root);
            CalculationWorkflowEvidenceLedger ledger =
                new CalculationWorkflowEvidenceLedger
                {
                    RootWorkflowId = root.RootWorkflowId,
                    SessionId = "session-" + root.RootWorkflowId,
                    Goal = "matrix " + root.RootWorkflowId,
                    Status = CalculationWorkflowEvidenceStatus.Completed,
                    CreatedAt = At,
                    UpdatedAt = At.AddMinutes(20)
                };
            CalculationWorkflowCausalityGraph causality =
                new CalculationWorkflowCausalityGraph
                {
                    RootWorkflowId = root.RootWorkflowId,
                    CapturedAt = At.AddMinutes(20)
                };
            CalculationWorkflowArtifactManifest manifest =
                new CalculationWorkflowArtifactManifest
                {
                    RootWorkflowId = root.RootWorkflowId,
                    CapturedAt = At.AddMinutes(20),
                    SourceDiscoveryCapturedAt = At
                };

            Dictionary<string, int> stageOrders =
                new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < root.Stages.Count; index++)
            {
                stageOrders[root.Stages[index]] = index + 1;
            }

            foreach (string stageId in root.Stages)
            {
                CalculationWorkflowStageEvidence stage =
                    new CalculationWorkflowStageEvidence
                    {
                        StageId = stageId,
                        StageType = stageId,
                        Order = stageOrders[stageId],
                        Status = CalculationWorkflowStageStatus.Completed,
                        StartedAt = At,
                        CompletedAt = At.AddMinutes(10)
                    };
                foreach (JobDefinition job in root.Jobs
                    .Where(item => item.StageId == stageId))
                {
                    stage.JobAttemptIds.Add(job.JobId);
                }

                ledger.Stages.Add(stage);
                causality.Nodes.Add(new CalculationWorkflowCausalityNode
                {
                    NodeId = "stage:" + stageId,
                    NodeKind = CalculationWorkflowCausalityNodeKind.Stage,
                    StageId = stageId,
                    Status = "Completed",
                    StageOrder = stageOrders[stageId]
                });
            }

            foreach (JobDefinition job in root.Jobs)
            {
                string jobDirectory = Path.Combine(JobsDirectory, job.JobId);
                Directory.CreateDirectory(jobDirectory);
                foreach (FileDefinition file in job.Files)
                {
                    if (file.Status
                        != CalculationWorkflowArtifactManifestStatus.Missing)
                    {
                        string fullPath = Path.Combine(
                            jobDirectory,
                            file.LogicalPath.Replace(
                                '/',
                                Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(
                            Path.GetDirectoryName(fullPath)!);
                        File.WriteAllText(
                            fullPath,
                            file.Content,
                            new UTF8Encoding(
                                encoderShouldEmitUTF8Identifier: false));
                    }
                }

                CalculationWorkflowJobAttemptEvidence attempt =
                    new CalculationWorkflowJobAttemptEvidence
                    {
                        CalculationJobId = job.JobId,
                        StageId = job.StageId,
                        ParentJobId = job.ParentJobId,
                        AttemptNumber = job.AttemptNumber,
                        State = job.State,
                        TaskType = job.TaskType,
                        Program = "ProgramX",
                        CorrectionPlanId = job.CorrectionPlanId,
                        CreatedAt = At,
                        StartedAt = At,
                        CompletedAt = At.AddMinutes(10),
                        UpdatedAt = At.AddMinutes(10)
                    };
                ledger.JobAttempts.Add(attempt);

                causality.Nodes.Add(new CalculationWorkflowCausalityNode
                {
                    NodeId = "job:" + job.JobId,
                    NodeKind = CalculationWorkflowCausalityNodeKind.JobAttempt,
                    JobId = job.JobId,
                    StageId = job.StageId,
                    Status = job.State.ToString(),
                    StageOrder = stageOrders[job.StageId],
                    TaskType = job.TaskType.ToString(),
                    Program = "ProgramX",
                    ParentJobId = job.ParentJobId,
                    CorrectionPlanId = job.CorrectionPlanId
                });
                causality.Edges.Add(new CalculationWorkflowCausalityEdge
                {
                    EdgeId = "contains:" + job.JobId,
                    EdgeKind = CalculationWorkflowCausalityEdgeKind.StageContainsJob,
                    FromNodeId = "stage:" + job.StageId,
                    ToNodeId = "job:" + job.JobId,
                    EvidenceKind = CalculationWorkflowCausalityEvidenceKind
                        .StageJobReference,
                    SourceField = "Stages[].JobAttemptIds",
                    IsRequired = true
                });
                if (!string.IsNullOrWhiteSpace(job.ParentJobId)
                    && root.Jobs.Any(item => item.JobId == job.ParentJobId))
                {
                    causality.Edges.Add(new CalculationWorkflowCausalityEdge
                    {
                        EdgeId = "recovery:" + job.JobId,
                        EdgeKind = CalculationWorkflowCausalityEdgeKind
                            .JobRecoveryOfJob,
                        FromNodeId = "job:" + job.ParentJobId,
                        ToNodeId = "job:" + job.JobId,
                        EvidenceKind = CalculationWorkflowCausalityEvidenceKind
                            .CorrectionPlanId,
                        SourceField = "CorrectionPlanId",
                        IsRequired = true
                    });
                }

                foreach (FileDefinition file in job.Files)
                {
                    string packagePath = "process/stages/"
                        + stageOrders[job.StageId].ToString("00")
                        + "-" + job.StageId + "/jobs/attempt-"
                        + job.AttemptNumber.ToString("00") + "_"
                        + job.JobId + "/" + file.LogicalPath;
                    string fullPath = Path.Combine(
                        jobDirectory,
                        file.LogicalPath.Replace(
                            '/',
                            Path.DirectorySeparatorChar));
                    bool exists = file.Status
                        != CalculationWorkflowArtifactManifestStatus.Missing;
                    byte[] bytes = exists
                        ? File.ReadAllBytes(fullPath)
                        : Array.Empty<byte>();
                    manifest.Files.Add(
                        new CalculationWorkflowArtifactManifestEntry
                        {
                            ArtifactId = job.JobId + ":" + file.LogicalPath,
                            StageId = job.StageId,
                            StageOrder = stageOrders[job.StageId],
                            CalculationJobId = job.JobId,
                            AttemptNumber = job.AttemptNumber,
                            LogicalPath = file.LogicalPath,
                            PackagePath = packagePath,
                            Role = CalculationWorkflowArtifactRole.PrimaryOutput,
                            SourceType = CalculationWorkflowArtifactSourceKind
                                .ExistingFile,
                            SourceReferenceId = job.JobId,
                            MediaType = "text/plain",
                            Status = file.Status,
                            Length = exists ? bytes.Length : null,
                            Sha256 = exists
                                ? Convert.ToHexString(SHA256.HashData(bytes))
                                    .ToLowerInvariant()
                                : string.Empty,
                            RequiredForCompleteness = true,
                            Reproducible = false,
                            IsDownloadAllowed = exists
                        });
                }

                CalculationJob calculationJob = new CalculationJob
                {
                    JobId = job.JobId,
                    RootWorkflowId = root.RootWorkflowId,
                    EvidenceStageId = job.StageId,
                    ParentJobId = job.ParentJobId,
                    AttemptNumber = job.AttemptNumber,
                    CorrectionPlanId = job.CorrectionPlanId,
                    State = job.State,
                    WorkspaceDirectory = jobDirectory,
                    RunDirectory = Path.Combine(jobDirectory, "run"),
                    CreatedAt = At,
                    StartedAt = At,
                    CompletedAt = At.AddMinutes(10),
                    Spec = new CalculationSpec
                    {
                        TaskType = job.TaskType,
                        Program = "ProgramX",
                        Method = "MethodX",
                        Basis = "BasisX"
                    }
                };
                Calculations.Jobs[job.JobId] = calculationJob;
                Calculations.Results[job.JobId] = new CalculationResult
                {
                    JobId = job.JobId,
                    NormalTermination = job.State != CalculationJobState.Failed,
                    ScfConverged = job.State != CalculationJobState.Failed,
                    FailureKind = job.State == CalculationJobState.Failed
                        ? CalculationFailureKind.ScfNotConverged
                        : CalculationFailureKind.None,
                    Program = "ProgramX",
                    Method = "MethodX",
                    Basis = "BasisX",
                    Charge = 0,
                    Multiplicity = 1
                };
                Calculations.Validations[job.JobId] =
                    new CalculationValidationReport
                    {
                        Passed = true,
                        Status = CalculationValidationStatus.Passed,
                        Summary = "ok",
                        ValidatorName = "matrix",
                        ValidatedAt = At.AddMinutes(10)
                    };
                Calculations.ParameterAudits[job.JobId] =
                    new CalculationParameterAudit
                    {
                        JobId = job.JobId,
                        Engine = "ProgramX",
                        TaskType = job.TaskType,
                        InputHash = new string('a', 64),
                        TranslatorName = "matrix",
                        TranslatorVersion = "1.0",
                        CreatedAt = At,
                        UpdatedAt = At
                    };
            }

            manifest.Summary = new CalculationWorkflowArtifactManifestSummary
            {
                FileCount = manifest.Files.Count,
                VerifiedCount = manifest.Files.Count(
                    file => file.Status
                        == CalculationWorkflowArtifactManifestStatus
                            .VerifiedForAssembly),
                RequiredFileCount = manifest.Files.Count,
                RequiredVerifiedCount = manifest.Files.Count(file =>
                    file.Status
                        == CalculationWorkflowArtifactManifestStatus
                            .VerifiedForAssembly),
                TotalBytes = manifest.Files.Sum(file => file.Length ?? 0),
                IsComplete = manifest.Files.All(file =>
                    file.Status
                        == CalculationWorkflowArtifactManifestStatus
                            .VerifiedForAssembly)
            };

            Ledgers.Add(ledger);
            Causality.Add(causality);
            Manifests.Add(manifest);

            ScientificResult result = new ScientificResult
            {
                Id = root.ResultId,
                Title = "Matrix result " + root.RootWorkflowId,
                Summary = "matrix",
                Status = ScientificResultStatus.Complete,
                CreatedAt = At,
                CompletedAt = At.AddMinutes(20)
            };
            CalculationPoint point = new CalculationPoint
            {
                Id = "point-" + root.RootWorkflowId,
                Name = "point",
                CalculationJobId = root.Jobs[0].JobId,
                CreatedAt = At,
                UpdatedAt = At
            };
            point.Provenance.RootWorkflowId = root.RootWorkflowId;
            result.PointSet.Points.Add(point);
            ScientificData.Add(result);
        }

        public MatrixFixture CreateRestartedFixture()
        {
            MatrixFixture fixture = new MatrixFixture(
                RootDirectory,
                ownsRoot: false);
            foreach (RootDefinition root in _roots)
            {
                fixture.AddRoot(root);
            }

            return fixture;
        }

        public async Task<MatrixPackage> BuildPackageAsync(
            string rootWorkflowId,
            string resultId,
            bool overwrite = false)
        {
            ReportPackageScope scope =
                ReportPackageScope.CreateCalculationRunArchive(
                    rootWorkflowId,
                    resultId);
            scope.CalculationConclusion =
                ReportCalculationConclusionStatus.Succeeded;
            scope.CapturedAt = At;
            ReportPackageRequest request = new ReportPackageRequest
            {
                RequestId = "matrix-request-" + rootWorkflowId,
                ResultId = resultId,
                Scope = scope,
                Profile = ReportPackageProfile.Archive,
                RequestedAt = At
            };
            ReportEvidenceSnapshotBuilder builder =
                new ReportEvidenceSnapshotBuilder(
                    Calculations,
                    Ledgers,
                    Causality,
                    Manifests,
                    ScientificData);
            ReportEvidenceSnapshot snapshot = await builder.BuildAsync(request);
            ReportDocument document = new ReportSectionComposer(
                DefaultReportSectionProviders.Create())
                .Compose(snapshot);
            ReportPackageAssemblyResult result =
                await new ReportPackageAssembler(
                    new ReportMarkdownRenderer())
                .AssembleAsync(new ReportPackageAssemblyRequest
                {
                    Document = document,
                    Snapshot = snapshot,
                    DestinationDirectory = PackagesDirectory,
                    PackageName = "matrix-" + rootWorkflowId,
                    OverwriteExisting = overwrite,
                    CreateZip = false
                });
            return new MatrixPackage
            {
                Snapshot = snapshot,
                Document = document,
                Result = result,
                Manifest = result.Manifest
            };
        }

        public void Dispose()
        {
            if (_ownsRoot && Directory.Exists(RootDirectory))
            {
                try
                {
                    Directory.Delete(RootDirectory, recursive: true);
                }
                catch
                {
                    // 测试清理失败不影响断言结果。
                }
            }
        }
    }

    private sealed class MatrixPackage
    {
        public ReportEvidenceSnapshot Snapshot { get; set; } =
            new ReportEvidenceSnapshot();

        public ReportDocument Document { get; set; } = new ReportDocument();

        public ReportPackageAssemblyResult Result { get; set; } =
            new ReportPackageAssemblyResult();

        public ReportPackageManifest? Manifest { get; set; }
    }

    private sealed class RootDefinition
    {
        public string RootWorkflowId { get; set; } = string.Empty;

        public string ResultId { get; set; } = string.Empty;

        public List<string> Stages { get; set; } = new List<string>();

        public List<JobDefinition> Jobs { get; set; } =
            new List<JobDefinition>();
    }

    private sealed class JobDefinition
    {
        public string JobId { get; set; } = string.Empty;

        public string StageId { get; set; } = string.Empty;

        public CalculationTaskType TaskType { get; set; }

        public CalculationJobState State { get; set; }

        public string ParentJobId { get; set; } = string.Empty;

        public string CorrectionPlanId { get; set; } = string.Empty;

        public int AttemptNumber { get; set; }

        public List<FileDefinition> Files { get; set; } =
            new List<FileDefinition>();
    }

    private sealed class FileDefinition
    {
        public string LogicalPath { get; set; } = string.Empty;

        public string Content { get; set; } = string.Empty;

        public CalculationWorkflowArtifactManifestStatus Status { get; set; } =
            CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly;
    }

    private sealed class FakeCalculationRepository
        : ICalculationRepository
    {
        public Dictionary<string, CalculationJob> Jobs { get; } = new();

        public Dictionary<string, CalculationResult> Results { get; } = new();

        public Dictionary<string, CalculationValidationReport> Validations
        {
            get;
        } = new();

        public Dictionary<string, CalculationParameterAudit> ParameterAudits
        {
            get;
        } = new();

        public Task SaveJobAsync(
            CalculationJob job,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationJob?> GetJobAsync(
            string jobId,
            CancellationToken cancellationToken = default)
        {
            Jobs.TryGetValue(jobId, out CalculationJob? job);
            return Task.FromResult(job);
        }

        public Task SaveResultAsync(
            CalculationResult result,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationResult?> GetResultAsync(
            string jobId,
            CancellationToken cancellationToken = default)
        {
            Results.TryGetValue(jobId, out CalculationResult? result);
            return Task.FromResult(result);
        }

        public Task SaveProcessingPlanAsync(
            CalculationProcessingPlan plan,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task SaveProgramProcessingPlanAsync(
            ProgramProcessingPlan plan,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task SaveValidationAsync(
            CalculationValidationReport report,
            string jobId,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationValidationReport?> GetValidationAsync(
            string jobId,
            CancellationToken cancellationToken = default)
        {
            Validations.TryGetValue(
                jobId,
                out CalculationValidationReport? report);
            return Task.FromResult(report);
        }

        public Task SaveParameterAuditAsync(
            CalculationParameterAudit audit,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationParameterAudit?> GetParameterAuditAsync(
            string jobId,
            CancellationToken cancellationToken = default)
        {
            ParameterAudits.TryGetValue(
                jobId,
                out CalculationParameterAudit? audit);
            return Task.FromResult(audit);
        }
    }

    private sealed class FakeLedgerRepository
        : ICalculationWorkflowEvidenceLedgerRepository
    {
        public Dictionary<string, CalculationWorkflowEvidenceLedger>
            Ledgers { get; } = new(StringComparer.Ordinal);

        public void Add(CalculationWorkflowEvidenceLedger ledger)
        {
            Ledgers[ledger.RootWorkflowId] = ledger;
        }

        public Task<CalculationWorkflowEvidenceLedger?> GetAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            Ledgers.TryGetValue(
                rootWorkflowId,
                out CalculationWorkflowEvidenceLedger? ledger);
            return Task.FromResult(ledger);
        }

        public Task SaveAsync(
            CalculationWorkflowEvidenceLedger ledger,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationWorkflowStageEvidence> EnsureStageAsync(
            string rootWorkflowId,
            CalculationWorkflowStageEvidence stage,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task AttachJobAsync(
            string rootWorkflowId,
            string stageId,
            CalculationJob job,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class FakeCausalityRepository
        : ICalculationWorkflowCausalityRepository
    {
        public Dictionary<string, CalculationWorkflowCausalityGraph> Graphs
        {
            get;
        } = new(StringComparer.Ordinal);

        public void Add(CalculationWorkflowCausalityGraph graph)
        {
            Graphs[graph.RootWorkflowId] = graph;
        }

        public Task<CalculationWorkflowCausalityGraph> BuildAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationWorkflowCausalityGraph?> GetAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            Graphs.TryGetValue(
                rootWorkflowId,
                out CalculationWorkflowCausalityGraph? graph);
            return Task.FromResult(graph);
        }
    }

    private sealed class FakeManifestRepository
        : ICalculationWorkflowArtifactManifestRepository
    {
        public Dictionary<string, CalculationWorkflowArtifactManifest>
            Manifests { get; } = new(StringComparer.Ordinal);

        public void Add(CalculationWorkflowArtifactManifest manifest)
        {
            Manifests[manifest.RootWorkflowId] = manifest;
        }

        public Task<CalculationWorkflowArtifactManifest> BuildAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationWorkflowArtifactManifest?> GetAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            Manifests.TryGetValue(
                rootWorkflowId,
                out CalculationWorkflowArtifactManifest? manifest);
            return Task.FromResult(manifest);
        }

        public Task<CalculationWorkflowArtifactManifestVerification>
            VerifyAsync(
                string rootWorkflowId,
                string? packageRootDirectory = null,
                CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class FakeScientificDataRepository
        : IScientificDataRepository
    {
        public Dictionary<string, ScientificResult> Results { get; } =
            new(StringComparer.Ordinal);

        public void Add(ScientificResult result)
        {
            Results[result.Id] = result;
        }

        public Task SaveAsync(
            ScientificResult result,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<ScientificResult?> GetAsync(
            string resultId,
            CancellationToken cancellationToken = default)
        {
            Results.TryGetValue(resultId, out ScientificResult? result);
            return Task.FromResult(result);
        }

        public IReadOnlyList<ScientificResult> List()
        {
            return Results.Values.ToList();
        }
    }
}
