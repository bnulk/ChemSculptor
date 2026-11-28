using ChemSculptor.Agent;
using ChemSculptor.Compute;
using ChemSculptor.Conversation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ChemSculptor.Api;

/// <summary>
/// 智能体消息端点。
/// 只负责把 HTTP 请求转换为智能体请求并返回响应。
/// </summary>
public static class AgentEndpoints
{
    /// <summary>登记智能体消息路由。</summary>
    public static IEndpointRouteBuilder MapAgentEndpoints(IEndpointRouteBuilder app)
    {
        RouteGroupBuilder agent = EndpointRouteBuilderExtensions.MapGroup(app, "/agent");

        EndpointRouteBuilderExtensions.MapPost(agent, "/messages", SubmitMessageAsync);

        return app;
    }

    /// <summary>把客户端原始消息交给智能体处理。</summary>
    private static async Task<IResult> SubmitMessageAsync(
        AgentMessageRequest request,
        IAgentService agentService,
        ICalculationRepository calculationRepository,
        CancellationToken cancellationToken)
    {
        AgentRequest agentRequest = new AgentRequest();
        agentRequest.SessionId = request.SessionId;
        agentRequest.Text = request.Text;
        agentRequest.CoordinateText = request.CoordinateText;

        AgentResult result = await agentService.HandleMessageAsync(agentRequest, cancellationToken);

        if (!result.IsSupported)
        {
            AgentMessageResponse unsupported = new AgentMessageResponse();
            unsupported.TaskType = GetTaskTypeText(result);
            unsupported.Status = "Unsupported";
            unsupported.Message = result.Error;
            unsupported.Diagnostics = new List<string>(result.Diagnostics);
            unsupported.RequiresUserAction = result.RequiresUserAction;
            unsupported.Questions = ConvertQuestions(result.Questions);
            unsupported.AppliedParameters =
                ConvertParameters(result.AppliedParameters);
            return Results.BadRequest(unsupported);
        }

        AgentMessageResponse response = new AgentMessageResponse();
        response.TaskType = GetTaskTypeText(result);
        response.WorkflowId = result.WorkflowId;
        response.RootWorkflowId =
            await ResolveRootWorkflowIdAsync(
                result,
                calculationRepository,
                cancellationToken);
        response.AbsorptionSpectrumMode =
            result.TaskType == CalculationTaskType.TdDft
                ? result.AbsorptionSpectrumMode.ToString()
                : string.Empty;
        response.JobId = result.JobId;
        response.Status = result.Status;
        response.InputFilePath = result.InputFilePath;
        response.OutputFilePath = result.OutputFilePath;
        response.Message = result.Message;
        response.Diagnostics = new List<string>(result.Diagnostics);
        response.RequiresUserAction = result.RequiresUserAction;
        response.Questions = ConvertQuestions(result.Questions);
        response.AppliedParameters =
            ConvertParameters(result.AppliedParameters);
        response.OptimizationConverged =
            result.OptimizationConverged;
        response.OptimizationStepCount =
            result.OptimizationStepCount;
        response.FinalEnergy = result.FinalEnergy;
        response.FinalStructure = result.FinalStructure;
        response.MaximumForce = result.MaximumForce;
        response.RmsForce = result.RmsForce;
        response.MaximumDisplacement =
            result.MaximumDisplacement;
        response.RmsDisplacement = result.RmsDisplacement;
        response.CorrectionCount = result.CorrectionCount;
        response.FinalJobId = result.FinalJobId;
        response.OptimizationJobId =
            result.OptimizationJobId;
        response.TddftJobId = result.TddftJobId;
        response.ScientificResultId =
            result.ScientificResultId;
        response.NtoSelectionMode =
            result.TaskType == CalculationTaskType.Nto
                ? result.NtoSelectionMode.ToString()
                : string.Empty;
        response.NtoSelectedStateCount =
            result.NtoSelectedStateCount;
        response.NtoJobIds =
            new List<string>(result.NtoJobIds);
        response.ExcitedStateCount =
            result.ExcitedStateCount;
        response.StrongestExcitedStateIndex =
            result.StrongestExcitedStateIndex;
        response.MaximumWavelengthNm =
            result.MaximumWavelengthNm;
        response.MaximumOscillatorStrength =
            result.MaximumOscillatorStrength;
        response.WavefunctionStabilityStatus =
            result.WavefunctionStabilityStatus;
        response.WavefunctionStabilitySummary =
            result.WavefunctionStabilitySummary;
        response.FrequencyAnalysisStatus =
            result.FrequencyAnalysisStatus;
        response.FrequencyCount = result.FrequencyCount;
        response.ImaginaryFrequencyCount =
            result.ImaginaryFrequencyCount;
        response.MinimumFrequency =
            result.MinimumFrequency;
        response.IsMinimum = result.IsMinimum;

        return Results.Ok(response);
    }

    private static async Task<string> ResolveRootWorkflowIdAsync(
        AgentResult result,
        ICalculationRepository repository,
        CancellationToken cancellationToken)
    {
        List<string> candidates = new List<string>
        {
            result.FinalJobId,
            result.JobId,
            result.OptimizationJobId,
            result.TddftJobId
        };
        candidates.AddRange(result.NtoJobIds);

        foreach (string candidate in candidates
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal))
        {
            CalculationJob? job = await repository.GetJobAsync(
                candidate,
                cancellationToken);
            if (job == null)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(job.RootWorkflowId))
            {
                return job.RootWorkflowId;
            }

            return job.JobId;
        }

        return string.Empty;
    }

    private static List<AgentQuestionResponse> ConvertQuestions(
        List<ConversationQuestion> questions)
    {
        List<AgentQuestionResponse> responses =
            new List<AgentQuestionResponse>();

        for (int index = 0; index < questions.Count; index++)
        {
            ConversationQuestion question = questions[index];
            AgentQuestionResponse response =
                new AgentQuestionResponse();
            response.QuestionId = question.QuestionId;
            response.QuestionType = question.QuestionType;
            response.Text = question.Text;
            response.Options = new List<string>(question.Options);
            response.RiskLevel = question.RiskLevel.ToString();
            responses.Add(response);
        }

        return responses;
    }

    private static List<AgentAppliedParameterResponse> ConvertParameters(
        List<ResolvedCalculationParameter> parameters)
    {
        List<AgentAppliedParameterResponse> responses =
            new List<AgentAppliedParameterResponse>();

        for (int index = 0; index < parameters.Count; index++)
        {
            ResolvedCalculationParameter parameter = parameters[index];
            CalculationParameterDefinition? definition =
                CalculationParameterCatalog.Find(parameter.Key);
            AgentAppliedParameterResponse response =
                new AgentAppliedParameterResponse();
            response.Key = parameter.Key;
            response.DisplayName = definition == null
                ? parameter.Key
                : definition.DisplayName;
            response.Value = parameter.Value;
            response.RawText = parameter.RawText;
            response.Source = parameter.Source.ToString();
            response.Confidence = parameter.Confidence;
            response.RiskLevel = parameter.RiskLevel.ToString();
            response.RequiresApproval = parameter.RequiresApproval;
            response.TranslatedKeyword = parameter.TranslatedKeyword;
            responses.Add(response);
        }

        return responses;
    }

    private static string GetTaskTypeText(AgentResult result)
    {
        if (result.TaskType == null)
        {
            return string.Empty;
        }

        return result.TaskType.Value.ToString();
    }
}
