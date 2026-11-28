using System.Globalization;
using System.Text.Json;
using ChemSculptor.Anomaly.Models;
using ChemSculptor.Compute;
using ChemSculptor.InputProcessor.GeometryIntake;
using ChemSculptor.Reporting;
using ChemSculptor.Reporting.Domains;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Core.Tests;

/// <summary>领域章节提供者和通用报告层解耦测试。</summary>
public class ReportDomainSectionProviderTests
{
    private const string RootWorkflowId = "workflow-domain";
    private const string ResultId = "result-domain";
    private const string StageId = "domain-stage";

    private static readonly DateTimeOffset At =
        new DateTimeOffset(2026, 11, 28, 2, 0, 0, TimeSpan.Zero);

    /// <summary>单点作业应插入通用层之外的领域章节。</summary>
    [Fact]
    public void SinglePointWorkflowInsertsDomainSection()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot(
            CreateSinglePointJob());
        ReportDocument generic = ComposeGeneric(snapshot);
        ReportDocument document = ComposeDomain(
            generic,
            snapshot,
            new ReportDomainEvidenceSet());

        ReportSection section = Section(
            document,
            ReportDomainSectionIds.SinglePoint);
        string text = Flatten(section);
        Assert.Contains("job-sp", text);
        Assert.Contains("-10.5", text);
        Assert.Contains("Passed", text);
        Assert.Equal(
            generic.Sections.Select(item => item.Id),
            document.Sections
                .Take(generic.Sections.Count)
                .Select(item => item.Id));
    }

    /// <summary>优化结果应展示能量、收敛指标和最终几何。</summary>
    [Fact]
    public void OptimizationWorkflowInsertsEnergyConvergenceAndGeometry()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        ReportDomainEvidenceSet evidence = new ReportDomainEvidenceSet();
        evidence.Optimizations.Add(CreateOptimization());

        ReportDocument document = ComposeDomain(
            ComposeGeneric(snapshot),
            snapshot,
            evidence);
        ReportSection section = Section(
            document,
            ReportDomainSectionIds.Optimization);
        string text = Flatten(section);

        Assert.Contains("job-opt", text);
        Assert.Contains("-20.25", text);
        Assert.Contains("最大力", text);
        Assert.Contains("0.01", text);
        Assert.Contains("C", text);
        Assert.Contains("0.00000000", text);
    }

    /// <summary>opt freq 应同时插入优化和振动分析章节。</summary>
    [Fact]
    public void OptFreqWorkflowInsertsOptimizationAndFrequencySections()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        ReportDomainEvidenceSet evidence = new ReportDomainEvidenceSet();
        evidence.Optimizations.Add(CreateOptimization());
        evidence.Frequencies.Add(CreateFrequency());

        ReportDocument document = ComposeDomain(
            ComposeGeneric(snapshot),
            snapshot,
            evidence);

        string optimization = Flatten(Section(
            document,
            ReportDomainSectionIds.Optimization));
        string frequency = Flatten(Section(
            document,
            ReportDomainSectionIds.Frequency));

        Assert.Contains("-20.25", optimization);
        Assert.Contains("job-freq", frequency);
        Assert.Contains("虚频", frequency);
        Assert.Contains("0.5", frequency);
    }

    /// <summary>吸收光谱应同时插入 TDDFT 和吸收光谱章节。</summary>
    [Fact]
    public void AbsorptionWorkflowInsertsTddftAndAbsorptionSections()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        TddftCalculationResult tddft = CreateTddft();
        ReportDomainEvidenceSet evidence = new ReportDomainEvidenceSet();
        evidence.TddftResults.Add(tddft);
        evidence.AbsorptionSpectra.Add(CreateAbsorption(tddft));

        ReportDocument document = ComposeDomain(
            ComposeGeneric(snapshot),
            snapshot,
            evidence);

        string tddftText = Flatten(Section(
            document,
            ReportDomainSectionIds.Tddft));
        string absorptionText = Flatten(Section(
            document,
            ReportDomainSectionIds.AbsorptionSpectrum));

        Assert.Contains("job-tddft", tddftText);
        Assert.Contains("302", tddftText);
        Assert.Contains("0.65", tddftText);
        Assert.Contains("OptimizeThenTddft", absorptionText);
        Assert.Contains("absorption-result", absorptionText);
        Assert.Contains("302", absorptionText);
    }

    /// <summary>NTO 章节必须展示状态、波长、振子强度、权重、文件和备注。</summary>
    [Fact]
    public void NtoWorkflowInsertsRequiredColumns()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        snapshot.ArtifactManifest = CreateNtoManifest();
        ReportDomainEvidenceSet evidence = new ReportDomainEvidenceSet();
        evidence.NtoResults.Add(CreateNto());
        evidence.NtoWeights.Add(new NtoWeightEvidence
        {
            StateId = "nto-state-1",
            StateIndex = 1,
            Weight = 0.87,
            SourceId = "nto-weight-1",
            Note = "singular-value weight"
        });

        ReportDocument document = ComposeDomain(
            ComposeGeneric(snapshot),
            snapshot,
            evidence);
        ReportSection section = Section(
            document,
            ReportDomainSectionIds.Nto);
        string text = Flatten(section);

        Assert.Contains("状态 ID", text);
        Assert.Contains("波长/nm", text);
        Assert.Contains("振子强度", text);
        Assert.Contains("NTO 权重", text);
        Assert.Contains("文件位置", text);
        Assert.Contains("备注", text);
        Assert.Contains("S1", text);
        Assert.Contains("302", text);
        Assert.Contains("0.55", text);
        Assert.Contains("0.87", text);
        Assert.Contains("process/nto/output.log", text);
        Assert.Contains("NTO completed", text);

        string markdown = new ReportMarkdownRenderer().Render(document);
        Assert.Contains("## 其他章节", markdown);
        Assert.Contains("NTO 自然过渡轨道", markdown);
        Assert.Contains("0.87", markdown);
    }

    /// <summary>稳定性证据应展示状态、本征向量和跃迁分量。</summary>
    [Fact]
    public void StabilityWorkflowInsertsEigenvectorEvidence()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        ReportDomainEvidenceSet evidence = new ReportDomainEvidenceSet();
        evidence.StabilityChecks.Add(CreateStability());

        ReportDocument document = ComposeDomain(
            ComposeGeneric(snapshot),
            snapshot,
            evidence);
        string text = Flatten(Section(
            document,
            ReportDomainSectionIds.Stability));

        Assert.Contains("Unstable", text);
        Assert.Contains("internal", text);
        Assert.Contains("Triplet", text);
        Assert.Contains("-0.12", text);
        Assert.Contains("0.91", text);
    }

    /// <summary>吸收光谱应能从已归档光谱观测值回退插入。</summary>
    [Fact]
    public void AbsorptionObservableFallbackInsertsDomainSection()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        TddftExcitedState state = new TddftExcitedState
        {
            StateIndex = 1,
            StateLabel = "S1",
            EnergyEv = 4.1,
            WavelengthNm = 302.0,
            OscillatorStrength = 0.65
        };
        ScientificResult result = new ScientificResult
        {
            Id = ResultId,
            Status = ScientificResultStatus.Complete
        };
        ScientificObservable spectrum = new ScientificObservable
        {
            Id = "observable-abs",
            Name = "Absorption spectrum",
            Kind = ScientificObservableKind.Spectrum,
            NumericValue = 302.0,
            Unit = "nm",
            TextValue = JsonSerializer.Serialize(
                new[] { state },
                new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };
        spectrum.Metadata["strongestStateIndex"] = "1";
        spectrum.Metadata["strongestOscillatorStrength"] = "0.65";
        spectrum.Metadata["excitedStateCount"] = "1";
        result.Observables.Add(spectrum);
        snapshot.ScientificResult = result;

        ReportDocument document = ComposeDomain(
            ComposeGeneric(snapshot),
            snapshot,
            new ReportDomainEvidenceSet());
        string text = Flatten(Section(
            document,
            ReportDomainSectionIds.AbsorptionSpectrum));

        Assert.Contains("observable-abs", text);
        Assert.Contains("S1", text);
        Assert.Contains("302", text);
        Assert.Contains("0.65", text);
    }

    /// <summary>优化应能从科学成果元数据和最终几何回退插入。</summary>
    [Fact]
    public void OptimizationMetadataFallbackInsertsDomainSection()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        ScientificResult result = new ScientificResult
        {
            Id = ResultId,
            Status = ScientificResultStatus.Complete
        };
        result.Metadata["jobId"] = "job-opt";
        result.Metadata["program"] = "ProgramX";
        result.Metadata["method"] = "MethodX";
        result.Metadata["basis"] = "BasisX";
        result.Metadata["stepCount"] = "5";
        result.Metadata["finalEnergy"] = "-20.25";
        CalculationPoint point = new CalculationPoint
        {
            Id = "point-opt"
        };
        point.Geometry.Atoms.Add(new PointAtom
        {
            Index = 1,
            Element = "C",
            AtomicNumber = 6,
            X = 0,
            Y = 0,
            Z = 0
        });
        result.PointSet.Points.Add(point);
        snapshot.ScientificResult = result;

        ReportDocument document = ComposeDomain(
            ComposeGeneric(snapshot),
            snapshot,
            new ReportDomainEvidenceSet());
        string text = Flatten(Section(
            document,
            ReportDomainSectionIds.Optimization));

        Assert.Contains("job-opt", text);
        Assert.Contains("-20.25", text);
        Assert.Contains("C", text);
        Assert.Contains("0.00000000", text);
    }

    /// <summary>领域组合不能修改通用章节或破坏确定性。</summary>
    [Fact]
    public void DomainCompositionKeepsGenericSectionsAndIsDeterministic()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        ReportDocument generic = ComposeGeneric(snapshot);
        List<string> genericIds = generic.Sections
            .Select(section => section.Id)
            .ToList();

        ReportDomainEvidenceSet evidence = new ReportDomainEvidenceSet();
        evidence.Optimizations.Add(CreateOptimization());
        evidence.Frequencies.Add(CreateFrequency());

        ReportDomainSectionComposer composer = new ReportDomainSectionComposer(
            DefaultReportDomainSectionProviders.Create());
        ReportDocument first = composer.Compose(generic, snapshot, evidence);
        ReportDocument second = composer.Compose(generic, snapshot, evidence);

        Assert.Equal(genericIds, generic.Sections.Select(section => section.Id));
        Assert.Equal(
            genericIds,
            first.Sections.Take(genericIds.Count)
                .Select(section => section.Id));
        Assert.Equal(first.DocumentId, second.DocumentId);
        Assert.Equal(
            new ReportMarkdownRenderer().Render(first),
            new ReportMarkdownRenderer().Render(second));
        Assert.DoesNotContain(
            ReportSectionIds.All,
            id => id.StartsWith("domain-", StringComparison.Ordinal));
    }

    /// <summary>请求领域章节时只插入被请求的领域章节。</summary>
    [Fact]
    public void RequestedDomainSectionFiltersOtherDomains()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        snapshot.Request.RequestedSectionIds = new List<string>
        {
            ReportDomainSectionIds.Nto
        };
        ReportDomainEvidenceSet evidence = new ReportDomainEvidenceSet();
        evidence.Optimizations.Add(CreateOptimization());
        evidence.NtoResults.Add(CreateNto());

        ReportDocument document = ComposeDomain(
            ComposeGeneric(snapshot),
            snapshot,
            evidence);

        Assert.Equal(
            new[] { ReportDomainSectionIds.Nto },
            document.Sections.Select(section => section.Id));
    }

    private static ReportDocument ComposeGeneric(
        ReportEvidenceSnapshot snapshot)
    {
        return new ReportSectionComposer(
            DefaultReportSectionProviders.Create())
            .Compose(snapshot);
    }

    private static ReportDocument ComposeDomain(
        ReportDocument generic,
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        return new ReportDomainSectionComposer(
                DefaultReportDomainSectionProviders.Create())
            .Compose(generic, snapshot, evidence);
    }

    private static ReportSection Section(
        ReportDocument document,
        string id)
    {
        return Assert.Single(
            document.Sections,
            section => section.Id == id);
    }

    private static string Flatten(ReportSection section)
    {
        List<string> values = new List<string>();
        foreach (ReportContentBlock block in section.Blocks)
        {
            values.Add(block.Id);
            values.Add(block.Title);
            values.Add(block.Text);
            values.AddRange(block.Values.SelectMany(
                pair => new[] { pair.Key, pair.Value }));
            values.AddRange(block.Columns);
            values.AddRange(block.Rows.SelectMany(row => row.Cells));
            values.AddRange(block.Rows.SelectMany(
                row => row.EvidenceReferences.Select(
                    reference => reference.EvidenceId)));
        }

        return string.Join("\n", values);
    }

    private static ReportEvidenceSnapshot CreateSnapshot(
        params ReportJobEvidence[] jobs)
    {
        ReportPackageScope scope =
            ReportPackageScope.CreateCalculationRunArchive(
                RootWorkflowId,
                ResultId);
        ReportPackageRequest request = new ReportPackageRequest
        {
            RequestId = "request-domain",
            ResultId = ResultId,
            Scope = scope,
            RequestedAt = At
        };

        ReportEvidenceSnapshot snapshot = new ReportEvidenceSnapshot
        {
            SnapshotId = "evidence-domain",
            SnapshotSha256 = new string('a', 64),
            RequestId = request.RequestId,
            ResultId = ResultId,
            RootWorkflowId = RootWorkflowId,
            Scope = scope,
            Request = request,
            ScientificConclusionStatus =
                ReportEvidenceSectionStatus.Incomplete,
            HasCalculationHistory = true,
            CalculationHistoryStatus =
                ReportEvidenceSectionStatus.Incomplete,
            Completeness = ReportEvidenceCompleteness.Partial,
            CreatedAt = At
        };
        snapshot.Jobs.AddRange(jobs);
        return snapshot;
    }

    private static ReportJobEvidence CreateSinglePointJob()
    {
        CalculationJob job = new CalculationJob
        {
            JobId = "job-sp",
            RootWorkflowId = RootWorkflowId,
            EvidenceStageId = StageId,
            State = CalculationJobState.Validated,
            Spec = new CalculationSpec
            {
                TaskType = CalculationTaskType.SinglePoint,
                Program = "ProgramX",
                Method = "MethodX",
                Basis = "BasisX",
                Charge = 0,
                Multiplicity = 1
            },
            CreatedAt = At,
            StartedAt = At,
            CompletedAt = At.AddMinutes(1)
        };

        return new ReportJobEvidence
        {
            JobId = job.JobId,
            StageId = StageId,
            AttemptNumber = 0,
            IsIndexed = true,
            Job = job,
            Result = new CalculationResult
            {
                JobId = job.JobId,
                Energy = -10.5,
                EnergyUnit = "Hartree",
                NormalTermination = true,
                ScfConverged = true,
                ScfIterations = 8,
                Program = "ProgramX",
                Method = "MethodX",
                Basis = "BasisX",
                Charge = 0,
                Multiplicity = 1
            },
            Validation = CreateValidation()
        };
    }

    private static OptimizationResult CreateOptimization()
    {
        OptimizationResult result = new OptimizationResult
        {
            JobId = "job-opt",
            Program = "ProgramX",
            Method = "MethodX",
            Basis = "BasisX",
            Charge = 0,
            Multiplicity = 1,
            NormalTermination = true,
            OptimizationConverged = true,
            StepCount = 5,
            FinalEnergy = -20.25,
            EnergyUnit = "Hartree",
            FinalConvergence = new OptimizationConvergence
            {
                Converged = true,
                Criteria = "Default",
                MaximumForce = 0.01,
                MaximumForceThreshold = 0.02,
                MaximumForceConverged = true,
                RmsForce = 0.005,
                RmsForceThreshold = 0.01,
                RmsForceConverged = true,
                MaximumDisplacement = 0.02,
                MaximumDisplacementThreshold = 0.03,
                MaximumDisplacementConverged = true,
                RmsDisplacement = 0.01,
                RmsDisplacementThreshold = 0.02,
                RmsDisplacementConverged = true
            }
        };
        result.FinalGeometry.Atoms.Add(new CanonicalAtom
        {
            Index = 1,
            Element = "C",
            X = 0,
            Y = 0,
            Z = 0
        });
        result.FinalGeometry.Atoms.Add(new CanonicalAtom
        {
            Index = 2,
            Element = "H",
            X = 1,
            Y = 0,
            Z = 0
        });
        return result;
    }

    private static FrequencyAnalysisResult CreateFrequency()
    {
        return new FrequencyAnalysisResult
        {
            JobId = "job-freq",
            Program = "ProgramX",
            Method = "MethodX",
            Basis = "BasisX",
            NormalTermination = true,
            Frequencies = new List<double> { -100.0, 0.5, 100.0 },
            AtomCount = 3,
            IsLinear = false,
            ExpectedFrequencyCount = 3,
            FrequencyCountMatchesExpected = true,
            ImaginaryFrequencyCount = 1,
            MinimumFrequency = -100.0,
            IsMinimum = false,
            ZeroPointCorrection = 0.1,
            ThermalCorrectionToEnergy = 0.2,
            ThermalCorrectionToEnthalpy = 0.3,
            ThermalCorrectionToGibbs = 0.4,
            OutputFilePath = "/server/jobs/job-freq/run/output.log"
        };
    }

    private static ReportStabilityEvidence CreateStability()
    {
        WavefunctionStabilityResult result = new WavefunctionStabilityResult
        {
            Status = WavefunctionStabilityStatus.Unstable,
            InstabilityKind = "internal",
            Summary = "internal instability",
            CurrentMultiplicity = 1,
            TargetMultiplicity = 3,
            ElectronicStateObjective = ElectronicStateObjective.GroundState
        };
        WavefunctionStabilityEigenvector eigenvector =
            new WavefunctionStabilityEigenvector
            {
                Index = 1,
                StateName = "Triplet-?Sym",
                Multiplicity = 3,
                Eigenvalue = -0.12,
                SpinSquared = 2.01
            };
        eigenvector.Transitions.Add(new WavefunctionStabilityTransition
        {
            FromOrbital = 1,
            ToOrbital = 2,
            Coefficient = 0.91
        });
        result.Eigenvectors.Add(eigenvector);

        return new ReportStabilityEvidence
        {
            JobId = "job-stab",
            StageId = "stability",
            Result = result
        };
    }

    private static TddftCalculationResult CreateTddft()
    {
        TddftCalculationResult result = new TddftCalculationResult
        {
            JobId = "job-tddft",
            Program = "ProgramX",
            Method = "MethodX",
            Basis = "BasisX",
            NormalTermination = true,
            GroundStateEnergy = -10.0,
            OutputFilePath = "/server/jobs/job-tddft/run/output.log"
        };
        TddftExcitedState state = new TddftExcitedState
        {
            StateIndex = 1,
            StateLabel = "S1",
            EnergyEv = 4.1,
            WavelengthNm = 302.0,
            OscillatorStrength = 0.65,
            S2 = 0.0
        };
        state.Transitions.Add(new TddftOrbitalTransition
        {
            FromOrbital = 20,
            ToOrbital = 21,
            Coefficient = 0.8
        });
        result.ExcitedStates.Add(state);
        return result;
    }

    private static AbsorptionSpectrumSubmissionResult CreateAbsorption(
        TddftCalculationResult tddft)
    {
        return new AbsorptionSpectrumSubmissionResult
        {
            Succeeded = true,
            Message = "absorption completed",
            Mode = AbsorptionSpectrumMode.OptimizeThenTddft,
            RootWorkflowId = RootWorkflowId,
            ScientificResultId = "absorption-result",
            Optimization = new OptimizationSubmissionResult
            {
                Succeeded = true,
                FinalJobId = "job-opt"
            },
            Tddft = new TddftSubmissionResult
            {
                Succeeded = true,
                Job = new CalculationJob
                {
                    JobId = "job-tddft"
                },
                Result = tddft
            }
        };
    }

    private static NtoWorkflowResult CreateNto()
    {
        NtoWorkflowResult workflow = new NtoWorkflowResult
        {
            Succeeded = true,
            Status = NtoWorkflowStatus.Completed,
            Message = "NTO completed",
            SourceTddftJobId = "job-tddft",
            SelectionMode = NtoSelectionMode.Default
        };
        workflow.SelectedStates.Add(new NtoSelectedState
        {
            StateId = "nto-state-1",
            StateIndex = 1,
            StateLabel = "S1",
            ExcitationEnergyEv = 4.1,
            WavelengthNm = 302.0,
            OscillatorStrength = 0.55
        });
        workflow.TransitionResults.Add(new NtoTransitionResult
        {
            Succeeded = true,
            Message = "NTO completed",
            JobId = "job-nto",
            SourceJobId = "job-tddft",
            StateIndex = 1,
            StateLabel = "S1",
            NormalTermination = true,
            NtoFound = true,
            OutputFilePath = "/server/jobs/job-nto/run/output.log"
        });
        return workflow;
    }

    private static CalculationWorkflowArtifactManifest CreateNtoManifest()
    {
        CalculationWorkflowArtifactManifest manifest =
            new CalculationWorkflowArtifactManifest
            {
                RootWorkflowId = RootWorkflowId,
                CapturedAt = At,
                SourceDiscoveryCapturedAt = At
            };
        manifest.Files.Add(new CalculationWorkflowArtifactManifestEntry
        {
            ArtifactId = "nto-artifact",
            StageId = StageId,
            StageOrder = 1,
            CalculationJobId = "job-nto",
            AttemptNumber = 0,
            LogicalPath = "output.log",
            PackagePath = "process/nto/output.log",
            Role = CalculationWorkflowArtifactRole.PostProcessOutput,
            SourceType = CalculationWorkflowArtifactSourceKind.ExistingFile,
            SourceReferenceId = "nto-artifact",
            MediaType = "text/plain",
            Status = CalculationWorkflowArtifactManifestStatus
                .VerifiedForAssembly,
            Length = 100,
            Sha256 = new string('b', 64),
            RequiredForCompleteness = true,
            Reproducible = false,
            IsDownloadAllowed = true
        });
        manifest.Summary.FileCount = 1;
        manifest.Summary.VerifiedCount = 1;
        manifest.Summary.RequiredFileCount = 1;
        manifest.Summary.RequiredVerifiedCount = 1;
        manifest.Summary.TotalBytes = 100;
        manifest.Summary.IsComplete = true;
        return manifest;
    }

    private static CalculationValidationReport CreateValidation()
    {
        return new CalculationValidationReport
        {
            Passed = true,
            Status = CalculationValidationStatus.Passed,
            Summary = "ok",
            ValidatorName = "tests",
            ValidatedAt = At,
            Checks = new List<CalculationValidationCheck>
            {
                new CalculationValidationCheck
                {
                    Code = "check-1",
                    Passed = true,
                    Requirement = CalculationValidationRequirement.Required,
                    Scope = CalculationValidationScope.Numerical
                }
            }
        };
    }
}
