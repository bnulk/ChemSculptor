using System.IO.Compression;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ChemSculptor.WinForms.Models.Requests;
using ChemSculptor.WinForms.Models.Responses;
using ChemSculptor.WinForms.Models.Ui;

namespace ChemSculptor.WinForms;

/// <summary>
/// ChemSculptor 客户端主窗口。
/// 界面分为左侧会话列表、中间对话区、底部输入区。
/// </summary>
public sealed class MainForm : Form
{
    // HTTP 客户端：用于与本地或远程 ChemSculptor.Api 通信。
    private readonly HttpClient _http;

    // 会话与任务运行状态。
    private readonly List<ChatSession> _sessions;
    private readonly Dictionary<string, CalculationJobItem> _calculations;
    private readonly System.Windows.Forms.Timer _timer;

    // 界面控件。
    private readonly TextBox _serverUrlBox;
    private readonly Button _selectFileButton;
    private readonly Button _saveResultButton;
    private readonly ComboBox _saveFormatBox;
    private readonly ProgressBar _saveProgressBar;
    private readonly Label _saveProgressLabel;
    private readonly Label _fileLabel;
    private readonly Button _newSessionButton;
    private readonly ListBox _sessionList;
    private readonly Panel _chatPanel;
    private readonly FlowLayoutPanel _chatFlow;
    private readonly TextBox _inputBox;
    private readonly Button _sendTextButton;
    private readonly Button _cancelJobButton;

    private ChatSession? _activeSession;
    private string? _selectedFilePath;
    private string? _latestResultText;
    private string _latestArtifactJobId = string.Empty;
    private string _latestRootWorkflowId = string.Empty;
    private string _latestScientificResultId = string.Empty;
    private string _activeCalculationId = string.Empty;
    private bool _polling;
    private int _sessionCounter;

    /// <summary>初始化窗口、控件与事件订阅。</summary>
    public MainForm()
    {
        _http = new HttpClient();
        _http.Timeout = TimeSpan.FromHours(1);

        _sessions = new List<ChatSession>();
        _calculations = new Dictionary<string, CalculationJobItem>(
            StringComparer.OrdinalIgnoreCase);
        _timer = new System.Windows.Forms.Timer();
        _timer.Interval = 1500;

        _serverUrlBox = new TextBox();
        _serverUrlBox.Text = "http://127.0.0.1:5178";
        _serverUrlBox.Width = 180;

        _selectFileButton = new Button();
        _selectFileButton.Text = "选择 txt";
        _selectFileButton.AutoSize = true;

        _saveResultButton = new Button();
        _saveResultButton.Text = "保存完整包";
        _saveResultButton.AutoSize = true;
        _saveResultButton.Enabled = false;

        _saveFormatBox = new ComboBox();
        _saveFormatBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _saveFormatBox.Width = 110;
        _saveFormatBox.Items.Add("ZIP 压缩包");
        _saveFormatBox.Items.Add("解压目录");
        _saveFormatBox.SelectedIndex = 0;

        _saveProgressBar = new ProgressBar();
        _saveProgressBar.Width = 160;
        _saveProgressBar.Height = 18;
        _saveProgressBar.Style = ProgressBarStyle.Continuous;
        _saveProgressBar.Minimum = 0;
        _saveProgressBar.Maximum = 100;
        _saveProgressBar.Visible = false;

        _saveProgressLabel = new Label();
        _saveProgressLabel.AutoSize = true;
        _saveProgressLabel.Padding = new Padding(0, 5, 0, 0);
        _saveProgressLabel.Visible = false;

        _fileLabel = new Label();
        _fileLabel.Text = "未选择文件";
        _fileLabel.AutoSize = true;
        _fileLabel.MaximumSize = new Size(360, 0);

        _newSessionButton = new Button();
        _newSessionButton.Text = "新建会话";
        _newSessionButton.Dock = DockStyle.Top;
        _newSessionButton.Height = 36;

        _sessionList = new ListBox();
        _sessionList.Dock = DockStyle.Fill;
        _sessionList.IntegralHeight = false;

        _chatPanel = new Panel();
        _chatPanel.Dock = DockStyle.Fill;
        _chatPanel.AutoScroll = true;
        _chatPanel.BackColor = Color.FromArgb(249, 250, 251);

        _chatFlow = new FlowLayoutPanel();
        _chatFlow.Dock = DockStyle.Top;
        _chatFlow.AutoSize = true;
        _chatFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _chatFlow.FlowDirection = FlowDirection.TopDown;
        _chatFlow.WrapContents = false;
        _chatFlow.Padding = new Padding(10);

        _inputBox = new TextBox();
        _inputBox.Dock = DockStyle.Fill;
        _inputBox.Multiline = true;
        _inputBox.ScrollBars = ScrollBars.Vertical;
        _inputBox.PlaceholderText = "用自然语言描述目标（坐标/任务请配合 txt 按钮）...";

        _sendTextButton = new Button();
        _sendTextButton.Text = "发送";
        _sendTextButton.AutoSize = true;

        _cancelJobButton = new Button();
        _cancelJobButton.Text = "取消计算";
        _cancelJobButton.AutoSize = true;
        _cancelJobButton.Enabled = false;

        Text = "ChemSculptor";
        MinimumSize = new Size(1100, 680);
        StartPosition = FormStartPosition.CenterScreen;

        BuildLayout();

        _newSessionButton.Click += OnNewSessionClick;
        _sessionList.SelectedIndexChanged += OnSessionIndexChanged;
        _selectFileButton.Click += OnSelectFileClick;
        _saveResultButton.Click += OnSaveResultClick;
        _sendTextButton.Click += OnSendTextClick;
        _cancelJobButton.Click += OnCancelJobClick;
        _timer.Tick += OnTimerTick;
        _timer.Start();

        CreateSession("新会话");
        AppendMessage("system", "欢迎使用 ChemSculptor。请选择坐标 txt，并在下方描述你的科研目标。");
        AppendMessage("hint", "提交后客户端会轮询计算状态，并显示结果和验证报告。");
    }

    /// <summary>构建三区界面布局。</summary>
    private void BuildLayout()
    {
        Panel sidebar = new Panel();
        sidebar.Dock = DockStyle.Fill;
        sidebar.BackColor = Color.FromArgb(247, 248, 250);
        sidebar.Padding = new Padding(8);

        Label sidebarTitle = new Label();
        sidebarTitle.Text = "会话";
        sidebarTitle.Dock = DockStyle.Top;
        sidebarTitle.Height = 32;
        sidebarTitle.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        sidebarTitle.TextAlign = ContentAlignment.MiddleLeft;

        Panel sidebarInner = new Panel();
        sidebarInner.Dock = DockStyle.Fill;
        sidebarInner.Controls.Add(_sessionList);
        sidebarInner.Controls.Add(_newSessionButton);

        sidebar.Controls.Add(sidebarInner);
        sidebar.Controls.Add(sidebarTitle);

        FlowLayoutPanel toolbar = new FlowLayoutPanel();
        toolbar.Dock = DockStyle.Top;
        toolbar.AutoSize = true;
        toolbar.Padding = new Padding(10, 6, 10, 6);

        Label serverLabel = new Label();
        serverLabel.Text = "服务地址：";
        serverLabel.AutoSize = true;
        serverLabel.Padding = new Padding(0, 6, 0, 0);

        toolbar.Controls.Add(serverLabel);
        toolbar.Controls.Add(_serverUrlBox);
        toolbar.Controls.Add(_selectFileButton);
        toolbar.Controls.Add(_fileLabel);
        toolbar.Controls.Add(_saveResultButton);
        toolbar.Controls.Add(_saveFormatBox);
        toolbar.Controls.Add(_saveProgressBar);
        toolbar.Controls.Add(_saveProgressLabel);

        TableLayoutPanel composer = new TableLayoutPanel();
        composer.Dock = DockStyle.Bottom;
        composer.Height = 120;
        composer.Padding = new Padding(10);
        composer.ColumnCount = 2;
        composer.RowCount = 1;
        composer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        composer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));

        FlowLayoutPanel actionColumn = new FlowLayoutPanel();
        actionColumn.Dock = DockStyle.Fill;
        actionColumn.FlowDirection = FlowDirection.TopDown;
        actionColumn.WrapContents = false;
        actionColumn.Controls.Add(_sendTextButton);
        actionColumn.Controls.Add(_cancelJobButton);

        composer.Controls.Add(_inputBox, 0, 0);
        composer.Controls.Add(actionColumn, 1, 0);

        _chatPanel.Controls.Add(_chatFlow);

        Panel mainArea = new Panel();
        mainArea.Dock = DockStyle.Fill;
        mainArea.Controls.Add(_chatPanel);
        mainArea.Controls.Add(composer);
        mainArea.Controls.Add(toolbar);

        SplitContainer split = new SplitContainer();
        split.Dock = DockStyle.Fill;
        split.Orientation = Orientation.Vertical;
        split.SplitterDistance = 250;
        split.FixedPanel = FixedPanel.Panel1;
        split.Panel1.Controls.Add(sidebar);
        split.Panel2.Controls.Add(mainArea);

        Controls.Add(split);
        Resize += OnFormResize;
    }

    /// <summary>窗口尺寸变化时重新计算消息卡片宽度。</summary>
    private void OnFormResize(object? sender, EventArgs e)
    {
        UpdateBubbleWidths();
    }

    /// <summary>新建会话按钮事件。</summary>
    private void OnNewSessionClick(object? sender, EventArgs e)
    {
        CreateSession("新会话");
    }

    /// <summary>切换会话事件。</summary>
    private void OnSessionIndexChanged(object? sender, EventArgs e)
    {
        SwitchSession();
    }

    /// <summary>选择 txt 文件事件。</summary>
    private void OnSelectFileClick(object? sender, EventArgs e)
    {
        SelectFile();
    }

    /// <summary>保存最近结果事件。</summary>
    private async void OnSaveResultClick(object? sender, EventArgs e)
    {
        await SaveWorkflowPackageAsync();
    }

    /// <summary>发送自然语言文本事件。</summary>
    private async void OnSendTextClick(object? sender, EventArgs e)
    {
        await SendTextAsync();
    }

    /// <summary>取消当前计算事件。</summary>
    private async void OnCancelJobClick(object? sender, EventArgs e)
    {
        await CancelActiveCalculationAsync();
    }

    /// <summary>定时轮询任务状态事件。</summary>
    private async void OnTimerTick(object? sender, EventArgs e)
    {
        await PollActiveCalculationsAsync();
        await PollPendingScientificSummariesAsync();
    }

    /// <summary>创建一个新的本地会话并选中它。</summary>
    private void CreateSession(string title)
    {
        _sessionCounter++;

        ChatSession session = new ChatSession();
        session.Id = "session-" + _sessionCounter.ToString();
        session.Title = title + " " + DateTime.Now.ToString("MM-dd HH:mm");

        _sessions.Add(session);
        _sessionList.Items.Add(session);
        _sessionList.SelectedItem = session;
    }

    /// <summary>切换到列表中选择的会话并刷新消息。</summary>
    private void SwitchSession()
    {
        if (_sessionList.SelectedItem == null)
        {
            return;
        }

        ChatSession? session = _sessionList.SelectedItem as ChatSession;
        if (session == null)
        {
            return;
        }

        _activeSession = session;
        RenderChat();
    }

    /// <summary>清空并重新绘制当前会话的全部消息。</summary>
    private void RenderChat()
    {
        _chatFlow.SuspendLayout();
        _chatFlow.Controls.Clear();

        if (_activeSession != null)
        {
            for (int index = 0; index < _activeSession.Messages.Count; index++)
            {
                AddBubble(_activeSession.Messages[index]);
            }
        }

        _chatFlow.ResumeLayout();
        UpdateBubbleWidths();
        ScrollToBottom();
    }

    /// <summary>向当前会话追加一条消息。</summary>
    private void AppendMessage(string role, string text)
    {
        if (_activeSession == null)
        {
            _activeSession = _sessions[_sessions.Count - 1];
        }

        ChatMessage message = new ChatMessage();
        message.Role = role;
        message.Text = text;
        message.Timestamp = DateTimeOffset.Now;

        _activeSession.Messages.Add(message);
        AddBubble(message);
        ScrollToBottom();
    }

    /// <summary>显示参数问题和已经应用的参数。</summary>
    private void AppendParameterFeedback(AgentMessageResultDto result)
    {
        if (result.AppliedParameters.Count > 0)
        {
            AppendMessage("system", "已应用参数：");

            for (int index = 0;
                index < result.AppliedParameters.Count;
                index++)
            {
                AgentAppliedParameterDto parameter =
                    result.AppliedParameters[index];
                string line =
                    parameter.DisplayName +
                    "：" +
                    parameter.Value;

                if (!string.IsNullOrWhiteSpace(
                    parameter.TranslatedKeyword))
                {
                    line =
                        line +
                        "（" +
                        parameter.TranslatedKeyword +
                        "）";
                }

                AppendMessage("hint", line);
            }
        }

        if (result.RequiresUserAction
            || result.Questions.Count > 0)
        {
            AppendMessage("system", "请补充或确认：");

            for (int index = 0;
                index < result.Questions.Count;
                index++)
            {
                AgentQuestionDto question =
                    result.Questions[index];
                string line =
                    (index + 1).ToString() +
                    ". " +
                    question.Text;

                if (question.Options.Count > 0)
                {
                    line =
                        line +
                        " 可选：" +
                        string.Join(
                            " / ",
                            question.Options);
                }

                AppendMessage("hint", line);
            }
        }

        for (int index = 0;
            index < result.Diagnostics.Count;
            index++)
        {
            AppendMessage(
                "hint",
                "诊断：" + result.Diagnostics[index]);
        }
    }

    /// <summary>显示优化结果摘要。</summary>
    private void AppendOptimizationFeedback(
        AgentMessageResultDto result)
    {
        bool isOptimization =
            string.Equals(
                result.TaskType,
                "Optimization",
                StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                result.TaskType,
                "OptimizationFrequency",
                StringComparison.OrdinalIgnoreCase);

        if (!isOptimization)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(result.JobId))
        {
            return;
        }

        AppendMessage("system", "优化结果：");
        AppendMessage(
            "hint",
            "是否收敛：" +
            FormatBoolean(result.OptimizationConverged));
        AppendMessage(
            "hint",
            "步数：" +
            result.OptimizationStepCount.ToString());
        AppendMessage(
            "hint",
            "最终能量：" +
            FormatNumber(result.FinalEnergy));
        AppendMessage(
            "hint",
            "最大力 / RMS 力：" +
            FormatNumber(result.MaximumForce) +
            " / " +
            FormatNumber(result.RmsForce));
        AppendMessage(
            "hint",
            "最大位移 / RMS 位移：" +
            FormatNumber(result.MaximumDisplacement) +
            " / " +
            FormatNumber(result.RmsDisplacement));
        AppendMessage(
            "hint",
            "修正次数：" +
            result.CorrectionCount.ToString());
        AppendMessage(
            "hint",
            "最终采用作业：" +
            (string.IsNullOrWhiteSpace(result.FinalJobId)
                ? result.JobId
                : result.FinalJobId));
        AppendMessage(
            "hint",
            "波函数稳定性：" +
            (string.IsNullOrWhiteSpace(
                result.WavefunctionStabilityStatus)
                ? "未提供"
                : result.WavefunctionStabilityStatus));

        if (!string.IsNullOrWhiteSpace(
            result.WavefunctionStabilitySummary))
        {
            AppendMessage(
                "hint",
                "稳定性说明：" +
                result.WavefunctionStabilitySummary);
        }

        AppendMessage(
            "hint",
            "振动分析：" +
            (string.IsNullOrWhiteSpace(
                result.FrequencyAnalysisStatus)
                ? "未提供"
                : result.FrequencyAnalysisStatus));
        AppendMessage(
            "hint",
            "频率数 / 虚频数：" +
            result.FrequencyCount.ToString() +
            " / " +
            result.ImaginaryFrequencyCount.ToString());
        AppendMessage(
            "hint",
            "最低频率：" +
            FormatNumber(result.MinimumFrequency));
        AppendMessage(
            "hint",
            "稳定最小点：" +
            FormatBoolean(result.IsMinimum));

        AppendMessage(
            "hint",
            "最终结构：" +
            (string.IsNullOrWhiteSpace(result.FinalStructure)
                ? "缺失"
                : result.FinalStructure));
    }

    /// <summary>显示吸收光谱和 TDDFT 单点结果摘要。</summary>
    private void AppendAbsorptionSpectrumFeedback(
        AgentMessageResultDto result)
    {
        if (!string.Equals(
            result.TaskType,
            "TdDft",
            StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(result.JobId))
        {
            return;
        }

        AppendMessage("system", "吸收光谱结果：");
        AppendMessage(
            "hint",
            "模式：" +
            (string.IsNullOrWhiteSpace(
                result.AbsorptionSpectrumMode)
                ? "未知"
                : result.AbsorptionSpectrumMode));
        AppendMessage(
            "hint",
            "TDDFT 作业：" +
            (string.IsNullOrWhiteSpace(result.TddftJobId)
                ? result.JobId
                : result.TddftJobId));

        if (!string.IsNullOrWhiteSpace(
            result.ScientificResultId))
        {
            AppendMessage(
                "hint",
                "科学成果：" +
                result.ScientificResultId);
        }

        if (!string.IsNullOrWhiteSpace(
            result.OptimizationJobId))
        {
            AppendMessage(
                "hint",
                "优化作业：" +
                result.OptimizationJobId);
        }

        AppendMessage(
            "hint",
            "激发态数量：" +
            result.ExcitedStateCount.ToString());
        AppendMessage(
            "hint",
            "最强吸收态：" +
            result.StrongestExcitedStateIndex.ToString() +
            "，波长 " +
            FormatNumber(result.MaximumWavelengthNm) +
            " nm，振子强度 " +
            FormatNumber(
                result.MaximumOscillatorStrength));
    }

    /// <summary>显示 NTO 工作流摘要。</summary>
    private void AppendNtoFeedback(
        AgentMessageResultDto result)
    {
        if (!string.Equals(
            result.TaskType,
            "Nto",
            StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        AppendMessage("system", "NTO 结果：");
        AppendMessage(
            "hint",
            "选择模式：" +
            (string.IsNullOrWhiteSpace(
                result.NtoSelectionMode)
                ? "未知"
                : result.NtoSelectionMode));
        AppendMessage(
            "hint",
            "选中激发态数量：" +
            result.NtoSelectedStateCount.ToString());

        if (result.NtoJobIds.Count > 0)
        {
            AppendMessage(
                "hint",
                "NTO 作业：" +
                string.Join("、", result.NtoJobIds));
        }
    }

    private static string FormatBoolean(bool? value)
    {
        if (!value.HasValue)
        {
            return "未知";
        }

        return value.Value ? "是" : "否";
    }

    private static string FormatNumber(double? value)
    {
        if (!value.HasValue)
        {
            return "缺失";
        }

        return value.Value.ToString(
            "G10",
            System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>把一条消息渲染成对话卡片。</summary>
    private void AddBubble(ChatMessage message)
    {
        Color backColor = Color.FromArgb(243, 244, 246);
        Color foreColor = Color.FromArgb(80, 80, 80);
        string prefix = "提示";

        if (message.Role == "user")
        {
            backColor = Color.FromArgb(220, 235, 255);
            foreColor = Color.FromArgb(20, 40, 80);
            prefix = "你";
        }
        else if (message.Role == "system")
        {
            backColor = Color.White;
            foreColor = Color.FromArgb(30, 30, 30);
            prefix = "ChemSculptor";
        }
        else if (message.Role == "error")
        {
            backColor = Color.FromArgb(255, 235, 235);
            foreColor = Color.FromArgb(120, 30, 30);
            prefix = "错误";
        }

        int width = Math.Max(320, _chatFlow.ClientSize.Width - 40);

        FlowLayoutPanel bubble = new FlowLayoutPanel();
        bubble.AutoSize = true;
        bubble.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        bubble.MaximumSize = new Size(width, 0);
        bubble.BackColor = backColor;
        bubble.Padding = new Padding(10);
        bubble.Margin = new Padding(2, 3, 2, 3);
        bubble.FlowDirection = FlowDirection.TopDown;
        bubble.WrapContents = false;

        Label header = new Label();
        header.AutoSize = true;
        header.Text = prefix + " · " + message.Timestamp.ToString("HH:mm:ss");
        header.ForeColor = Color.Gray;
        header.Font = new Font("Segoe UI", 8);

        Label body = new Label();
        body.AutoSize = true;
        body.MaximumSize = new Size(Math.Max(280, width - 24), 0);
        body.Text = message.Text;
        body.ForeColor = foreColor;
        body.Font = new Font("Segoe UI", 9.5f);

        bubble.Controls.Add(header);
        bubble.Controls.Add(body);
        _chatFlow.Controls.Add(bubble);
    }

    /// <summary>根据窗口宽度调整所有消息卡片的换行宽度。</summary>
    private void UpdateBubbleWidths()
    {
        if (_chatFlow.IsDisposed)
        {
            return;
        }

        int width = Math.Max(320, _chatFlow.ClientSize.Width - 40);

        for (int index = 0; index < _chatFlow.Controls.Count; index++)
        {
            Control control = _chatFlow.Controls[index];
            control.MaximumSize = new Size(width, 0);

            for (int childIndex = 0; childIndex < control.Controls.Count; childIndex++)
            {
                Control child = control.Controls[childIndex];
                child.MaximumSize = new Size(Math.Max(280, width - 24), 0);
            }
        }

        _chatFlow.PerformLayout();
    }

    /// <summary>把对话区滚动到底部。</summary>
    private void ScrollToBottom()
    {
        _chatPanel.PerformLayout();
        _chatPanel.AutoScrollPosition = new Point(0, _chatPanel.VerticalScroll.Maximum);
    }

    /// <summary>选择一个 txt 文件作为坐标或任务输入。</summary>
    private void SelectFile()
    {
        OpenFileDialog dialog = new OpenFileDialog();
        dialog.Title = "选择 txt 文件";
        dialog.Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";

        DialogResult result = dialog.ShowDialog(this);
        if (result == DialogResult.OK)
        {
            _selectedFilePath = dialog.FileName;
            _fileLabel.Text = dialog.FileName;
        }

        dialog.Dispose();
    }

    /// <summary>把用户自然语言原样发送给服务器。</summary>
    private async Task SendTextAsync()
    {
        string text = _inputBox.Text;

        if (string.IsNullOrWhiteSpace(text))
        {
            AppendMessage("error", "请先在输入框写下你的目标。");
            return;
        }

        _inputBox.Clear();
        AppendMessage("user", text);
        await SendAgentMessageAsync(text);
    }

    /// <summary>
    /// 把原始自然语言和当前坐标文件发送给服务器。
    /// 任务类型由服务器解释，客户端不做判断。
    /// </summary>
    private async Task SendAgentMessageAsync(string text)
    {
        string filePath;
        if (!TryGetSelectedFile(out filePath))
        {
            return;
        }

        try
        {
            string coordinateText = await File.ReadAllTextAsync(filePath);

            AgentMessageRequestDto request = new AgentMessageRequestDto();
            if (_activeSession == null)
            {
                request.SessionId = string.Empty;
            }
            else
            {
                request.SessionId = _activeSession.Id;
            }

            request.Text = text;
            request.CoordinateText = coordinateText;

            string json = JsonSerializer.Serialize(request);
            StringContent content = new StringContent(json, Encoding.UTF8, "application/json");

            HttpResponseMessage response =
                await _http.PostAsync(Endpoint("/agent/messages"), content);

            if (!response.IsSuccessStatusCode)
            {
                string errorText = await response.Content.ReadAsStringAsync();
                AppendMessage("error", "服务器处理失败：" + errorText);
                return;
            }

            AgentMessageResultDto? result =
                await response.Content.ReadFromJsonAsync<AgentMessageResultDto>();

            if (result == null)
            {
                AppendMessage("error", "服务器没有返回结果。");
                return;
            }

            AppendParameterFeedback(result);
            AppendOptimizationFeedback(result);
            AppendAbsorptionSpectrumFeedback(result);
            AppendNtoFeedback(result);

            if (result.RequiresUserAction
                && string.IsNullOrWhiteSpace(result.JobId))
            {
                return;
            }

            if (string.Equals(
                    result.TaskType,
                    "Nto",
                    StringComparison.OrdinalIgnoreCase)
                && string.Equals(
                    result.Status,
                    "NoPositiveOscillatorStrength",
                    StringComparison.OrdinalIgnoreCase))
            {
                AppendMessage("hint", result.Message);
                return;
            }

            if (string.Equals(
                    result.TaskType,
                    "Nto",
                    StringComparison.OrdinalIgnoreCase)
                && string.Equals(
                    result.Status,
                    "NoTddftSource",
                    StringComparison.OrdinalIgnoreCase))
            {
                AppendMessage(
                    "hint",
                    string.IsNullOrWhiteSpace(result.Message)
                        ? "当前会话没有可用的 TDDFT 源作业。"
                        : result.Message);
                return;
            }

            if (string.IsNullOrWhiteSpace(result.JobId))
            {
                AppendMessage("error", "服务器没有返回计算作业标识。");
                return;
            }

            AppendMessage(
                "system",
                "任务类型：" + result.TaskType +
                "，作业：" + result.JobId +
                "，状态：" + result.Status + "。");
            AppendMessage("hint", "输入文件：" + result.InputFilePath);
            AppendMessage("hint", "输出文件：" + result.OutputFilePath);
            AppendMessage("hint", result.Message);

            CalculationJobItem calculation = new CalculationJobItem();
            calculation.JobId = result.JobId;
            calculation.State = result.Status;
            calculation.ClientId = request.SessionId;
            calculation.RootWorkflowId = result.RootWorkflowId;
            calculation.ScientificResultId = result.ScientificResultId;
            _latestRootWorkflowId = result.RootWorkflowId;
            _latestScientificResultId = result.ScientificResultId;
            _calculations[calculation.JobId] = calculation;
            _activeCalculationId = calculation.JobId;
            _cancelJobButton.Enabled = true;

            await RefreshCalculationAsync(calculation);
        }
        catch (Exception ex)
        {
            AppendMessage("error", "服务器处理失败：" + ex.Message);
        }
    }

    /// <summary>轮询所有未结束计算作业的状态。</summary>
    private async Task PollActiveCalculationsAsync()
    {
        if (_polling)
        {
            return;
        }

        _polling = true;

        try
        {
            List<CalculationJobItem> activeCalculations =
                new List<CalculationJobItem>();

            foreach (KeyValuePair<string, CalculationJobItem> pair in _calculations)
            {
                if (!pair.Value.IsFinished)
                {
                    activeCalculations.Add(pair.Value);
                }
            }

            for (int index = 0; index < activeCalculations.Count; index++)
            {
                await RefreshCalculationAsync(activeCalculations[index]);
            }
        }
        catch (Exception ex)
        {
            AppendMessage("error", "轮询失败：" + ex.Message);
        }
        finally
        {
            _polling = false;
        }
    }

    /// <summary>刷新单个计算作业并在结束时读取结果和验证报告。</summary>
    private async Task RefreshCalculationAsync(CalculationJobItem calculation)
    {
        HttpResponseMessage statusResponse =
            await _http.GetAsync(
                Endpoint("/calculations/" + calculation.JobId + "/status"));

        if (!statusResponse.IsSuccessStatusCode)
        {
            return;
        }

        CalculationStatusDto? status =
            await statusResponse.Content.ReadFromJsonAsync<CalculationStatusDto>();

        if (status == null)
        {
            return;
        }

        string previousState = calculation.State;

        if (!string.IsNullOrWhiteSpace(status.State))
        {
            calculation.State = status.State;
        }

        if (!string.Equals(
            previousState,
            calculation.State,
            StringComparison.OrdinalIgnoreCase))
        {
            AppendMessage(
                "system",
                calculation.JobId + " 状态：" + calculation.State);
        }

        if (!IsTerminalState(calculation.State)
            || calculation.ResultText != null)
        {
            return;
        }

        calculation.IsFinished = true;

        if (!string.Equals(
            calculation.State,
            "Canceled",
            StringComparison.OrdinalIgnoreCase))
        {
            _latestArtifactJobId = calculation.JobId;
            if (!string.IsNullOrWhiteSpace(calculation.RootWorkflowId))
            {
                _latestRootWorkflowId = calculation.RootWorkflowId;
            }

            if (!string.IsNullOrWhiteSpace(
                calculation.ScientificResultId))
            {
                _latestScientificResultId =
                    calculation.ScientificResultId;
            }

            _saveResultButton.Enabled = true;
        }

        if (string.Equals(
            _activeCalculationId,
            calculation.JobId,
            StringComparison.OrdinalIgnoreCase))
        {
            _activeCalculationId = string.Empty;
            _cancelJobButton.Enabled = false;
        }

        if (string.Equals(
            calculation.State,
            "Canceled",
            StringComparison.OrdinalIgnoreCase))
        {
            calculation.NeedsClientSummary = false;
            calculation.ResultText = "计算已取消。";
            _latestResultText = calculation.ResultText;
            AppendMessage("system", calculation.ResultText);
            return;
        }

        CalculationResultDto? result = null;
        CalculationValidationDto? validation = null;

        HttpResponseMessage resultResponse =
            await _http.GetAsync(
                Endpoint("/calculations/" + calculation.JobId + "/result"));

        if (resultResponse.IsSuccessStatusCode)
        {
            result =
                await resultResponse.Content.ReadFromJsonAsync<CalculationResultDto>();
        }

        HttpResponseMessage validationResponse =
            await _http.GetAsync(
                Endpoint("/calculations/" + calculation.JobId + "/validation"));

        if (validationResponse.IsSuccessStatusCode)
        {
            validation =
                await validationResponse.Content.ReadFromJsonAsync<CalculationValidationDto>();
        }

        calculation.ResultText = BuildCalculationResultText(
            calculation,
            result,
            validation);
        _latestResultText = calculation.ResultText;
        AppendMessage(
            "system",
            calculation.JobId + " 计算结束：" +
            Environment.NewLine +
            calculation.ResultText);
        calculation.NeedsClientSummary = true;
    }

    /// <summary>轮询服务器是否已经生成客户端科学摘要。</summary>
    private async Task PollPendingScientificSummariesAsync()
    {
        List<CalculationJobItem> pending =
            new List<CalculationJobItem>();

        foreach (KeyValuePair<string, CalculationJobItem> pair in
            _calculations)
        {
            if (pair.Value.NeedsClientSummary)
            {
                pending.Add(pair.Value);
            }
        }

        for (int index = 0; index < pending.Count; index++)
        {
            CalculationJobItem calculation = pending[index];
            string clientId = string.IsNullOrWhiteSpace(
                calculation.ClientId)
                ? "client-anonymous"
                : calculation.ClientId;
            HttpResponseMessage response = await _http.PostAsync(
                Endpoint(
                    "/calculations/" +
                    calculation.JobId +
                    "/client-summary/send/" +
                    Uri.EscapeDataString(clientId)),
                null);

            if (!response.IsSuccessStatusCode)
            {
                continue;
            }

            ClientScientificSummaryDto? summary =
                await response.Content
                    .ReadFromJsonAsync<ClientScientificSummaryDto>();

            if (summary == null)
            {
                continue;
            }

            calculation.NeedsClientSummary = false;
            calculation.ClientSummaryText =
                BuildClientSummaryText(summary);
            _latestResultText = calculation.ClientSummaryText;
            AppendMessage(
                "system",
                BuildClientSummaryText(summary));
        }
    }

    /// <summary>把服务器科学摘要格式化为客户端对话文本。</summary>
    private static string BuildClientSummaryText(
        ClientScientificSummaryDto summary)
    {
        StringBuilder builder = new StringBuilder();
        builder.AppendLine("科学摘要：" + summary.Title);
        builder.AppendLine("状态：" + summary.Status);

        if (!string.IsNullOrWhiteSpace(summary.Summary))
        {
            builder.AppendLine(summary.Summary);
        }

        List<ClientScientificSummarySectionDto> sections =
            new List<ClientScientificSummarySectionDto>(
                summary.Sections);
        sections.Sort(CompareSummarySections);

        for (int index = 0; index < sections.Count; index++)
        {
            ClientScientificSummarySectionDto section =
                sections[index];
            builder.AppendLine();
            builder.AppendLine(section.Title + "：");
            builder.AppendLine(section.Text);
        }

        return builder.ToString().TrimEnd();
    }

    private static int CompareSummarySections(
        ClientScientificSummarySectionDto left,
        ClientScientificSummarySectionDto right)
    {
        return left.Order.CompareTo(right.Order);
    }

    /// <summary>取消当前正在运行的计算。</summary>
    private async Task CancelActiveCalculationAsync()
    {
        if (string.IsNullOrWhiteSpace(_activeCalculationId))
        {
            AppendMessage("error", "当前没有正在运行的计算作业。");
            return;
        }

        try
        {
            HttpResponseMessage response = await _http.PostAsync(
                Endpoint(
                    "/calculations/" +
                    _activeCalculationId +
                    "/cancel"),
                null);

            if (!response.IsSuccessStatusCode)
            {
                string errorText = await response.Content.ReadAsStringAsync();
                AppendMessage("error", "取消失败：" + errorText);
                return;
            }

            AppendMessage("system", "已请求取消作业：" + _activeCalculationId);
            _cancelJobButton.Enabled = false;
        }
        catch (Exception ex)
        {
            AppendMessage("error", "取消失败：" + ex.Message);
        }
    }

    private static bool IsTerminalState(string state)
    {
        return string.Equals(state, "Validated", StringComparison.OrdinalIgnoreCase)
            || string.Equals(state, "Failed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(state, "Canceled", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildCalculationResultText(
        CalculationJobItem calculation,
        CalculationResultDto? result,
        CalculationValidationDto? validation)
    {
        StringBuilder builder = new StringBuilder();
        builder.AppendLine("作业：" + calculation.JobId);
        builder.AppendLine("状态：" + calculation.State);

        if (result != null)
        {
            builder.AppendLine();
            builder.AppendLine("--- 计算结果 ---");

            if (result.Energy.HasValue)
            {
                builder.AppendLine(
                    "能量：" +
                    result.Energy.Value.ToString(
                        "G17",
                        System.Globalization.CultureInfo.InvariantCulture) +
                    " " +
                    result.EnergyUnit);
            }

            builder.AppendLine("程序：" + result.Program);
            builder.AppendLine("方法：" + result.Method);
            builder.AppendLine("基组：" + result.Basis);
            builder.AppendLine("正常终结：" + result.NormalTermination.ToString());
            builder.AppendLine("失败类别：" + result.FailureKind);
            builder.AppendLine("输出文件：" + result.OutputFilePath);

            for (int index = 0; index < result.Diagnostics.Count; index++)
            {
                CalculationDiagnosticDto diagnostic = result.Diagnostics[index];
                builder.AppendLine(
                    "诊断：" + diagnostic.Code + " - " + diagnostic.Message);
            }
        }
        else
        {
            builder.AppendLine("结果尚未就绪。");
        }

        if (validation != null)
        {
            builder.AppendLine();
            builder.AppendLine("--- 验证报告 ---");
            builder.AppendLine("验证：" + validation.Status);
            builder.AppendLine(validation.Summary);

            for (int index = 0; index < validation.Checks.Count; index++)
            {
                CalculationValidationCheckDto check = validation.Checks[index];

                if (!check.Passed)
                {
                    builder.AppendLine(
                        "未通过：" +
                        check.Code +
                        " [" +
                        check.Requirement +
                        "] - " +
                        check.Message);
                }
            }
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// 按根工作流请求完整成果包，并保存为 ZIP 或解压目录。
    /// </summary>
    private async Task SaveWorkflowPackageAsync()
    {
        if (string.IsNullOrWhiteSpace(_latestRootWorkflowId))
        {
            MessageBox.Show(
                this,
                "服务器尚未返回根工作流标识，当前不能保存完整成果包。",
                "ChemSculptor");
            return;
        }

        bool zipMode = _saveFormatBox.SelectedIndex == 0;
        string? zipPath = null;
        string? targetDirectory = null;

        if (zipMode)
        {
            SaveFileDialog saveDialog = new SaveFileDialog();
            saveDialog.Title = "保存完整成果包 ZIP";
            saveDialog.Filter = "ZIP 压缩包 (*.zip)|*.zip";
            saveDialog.FileName = "calculation-run-"
                + GetSafePathSegment(_latestRootWorkflowId, "workflow")
                + ".zip";
            if (saveDialog.ShowDialog(this) != DialogResult.OK)
            {
                saveDialog.Dispose();
                return;
            }

            zipPath = saveDialog.FileName;
            saveDialog.Dispose();
        }
        else
        {
            FolderBrowserDialog folderDialog = new FolderBrowserDialog();
            folderDialog.Description = "选择解压保存完整成果包的父目录";
            folderDialog.UseDescriptionForTitle = true;
            if (folderDialog.ShowDialog(this) != DialogResult.OK)
            {
                folderDialog.Dispose();
                return;
            }

            targetDirectory = Path.Combine(
                folderDialog.SelectedPath,
                "calculation-run-"
                    + GetSafePathSegment(
                        _latestRootWorkflowId,
                        "workflow"));
            folderDialog.Dispose();

            if (Directory.Exists(targetDirectory))
            {
                DialogResult overwrite = MessageBox.Show(
                    this,
                    "目录已存在，是否删除并重新解压？" +
                    Environment.NewLine +
                    targetDirectory,
                    "ChemSculptor",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (overwrite != DialogResult.Yes)
                {
                    return;
                }

                Directory.Delete(targetDirectory, recursive: true);
            }
        }

        _saveResultButton.Enabled = false;
        ShowSaveProgress(true);
        UpdateSaveProgress("正在提交根工作流成果包请求...", 5);
        string? temporaryZip = null;

        try
        {
            WorkflowPackageCreateRequestDto packageRequest =
                new WorkflowPackageCreateRequestDto();
            packageRequest.RootWorkflowId = _latestRootWorkflowId;
            packageRequest.ResultId = _latestScientificResultId;
            packageRequest.PackageName = string.Empty;
            packageRequest.OverwriteExisting = true;

            HttpResponseMessage createResponse =
                await _http.PostAsJsonAsync(
                    Endpoint("/packages"),
                    packageRequest);
            string createText =
                await createResponse.Content.ReadAsStringAsync();

            if (!createResponse.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    "创建成果包失败：" + createText);
            }

            WorkflowPackageCreateResponseDto? package =
                JsonSerializer.Deserialize<
                    WorkflowPackageCreateResponseDto>(
                    createText,
                    new JsonSerializerOptions(
                        JsonSerializerDefaults.Web));

            if (package == null
                || !package.Succeeded
                || string.IsNullOrWhiteSpace(package.PackageId))
            {
                string detail = package == null
                    ? "服务器没有返回成果包。"
                    : package.Error + Environment.NewLine
                        + string.Join(
                            Environment.NewLine,
                            package.Issues);
                throw new InvalidOperationException(detail);
            }

            UpdateSaveProgress(
                "阶段 " + package.StageCount.ToString() +
                "，作业 " + package.JobCount.ToString() +
                "，文件 " + package.FileCount.ToString() +
                "，已校验 " + package.VerifiedFileCount.ToString() +
                "/" + package.FileCount.ToString(),
                35);

            HttpResponseMessage zipResponse = await _http.GetAsync(
                Endpoint(package.ZipUrl),
                HttpCompletionOption.ResponseHeadersRead);
            if (!zipResponse.IsSuccessStatusCode)
            {
                string errorText =
                    await zipResponse.Content.ReadAsStringAsync();
                throw new InvalidOperationException(
                    "下载成果包 ZIP 失败：" + errorText);
            }

            if (zipMode)
            {
                await DownloadZipToFileAsync(
                    zipResponse,
                    zipPath!,
                    package.TotalBytes);
            }
            else
            {
                temporaryZip = Path.Combine(
                    Path.GetTempPath(),
                    "chemsculptor-package-"
                        + Guid.NewGuid().ToString("N")
                        + ".zip");
                await DownloadZipToFileAsync(
                    zipResponse,
                    temporaryZip,
                    package.TotalBytes);
                UpdateSaveProgress("正在解压完整成果包...", 92);
                Directory.CreateDirectory(targetDirectory!);
                ZipFile.ExtractToDirectory(
                    temporaryZip,
                    targetDirectory!,
                    overwriteFiles: true);
            }

            UpdateSaveProgress("完整成果包保存完成。", 100);
            string finalPath = zipMode
                ? zipPath!
                : targetDirectory!;
            AppendMessage(
                "system",
                "完整成果包保存完成：" + finalPath +
                "；阶段 " + package.StageCount.ToString() +
                "，作业 " + package.JobCount.ToString() +
                "，文件 " + package.FileCount.ToString() +
                "，已校验 " + package.VerifiedFileCount.ToString() + "。");
            MessageBox.Show(
                this,
                "完整成果包已保存到：" +
                Environment.NewLine +
                finalPath +
                Environment.NewLine +
                Environment.NewLine +
                "阶段：" + package.StageCount.ToString() +
                "，作业：" + package.JobCount.ToString() +
                "，文件：" + package.FileCount.ToString() +
                "，校验：" + package.VerifiedFileCount.ToString() +
                "/" + package.FileCount.ToString(),
                "ChemSculptor");
        }
        catch (Exception ex)
        {
            AppendMessage(
                "error",
                "保存完整成果包失败：" + ex.Message);
            MessageBox.Show(
                this,
                "保存完整成果包失败：" +
                Environment.NewLine +
                ex.Message,
                "ChemSculptor",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(temporaryZip))
            {
                try
                {
                    File.Delete(temporaryZip);
                }
                catch
                {
                    // 临时文件清理失败不影响已完成的保存。
                }
            }

            _saveResultButton.Enabled =
                !string.IsNullOrWhiteSpace(_latestRootWorkflowId);
            UpdateSaveProgress(string.Empty, 0);
            ShowSaveProgress(false);
        }
    }

    private async Task DownloadZipToFileAsync(
        HttpResponseMessage response,
        string targetPath,
        long fallbackTotalBytes)
    {
        string? directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        long contentLength =
            response.Content.Headers.ContentLength
            ?? fallbackTotalBytes;
        long copied = 0;

        await using Stream input =
            await response.Content.ReadAsStreamAsync();
        await using FileStream output = new FileStream(
            targetPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true);

        byte[] buffer = new byte[81920];
        while (true)
        {
            int read = await input.ReadAsync(buffer);
            if (read <= 0)
            {
                break;
            }

            await output.WriteAsync(buffer.AsMemory(0, read));
            copied += read;
            if (contentLength > 0)
            {
                int percent = 35 + (int)Math.Min(
                    55,
                    copied * 55 / contentLength);
                UpdateSaveProgress(
                    "正在下载完整成果包 ZIP... " +
                    (copied / 1024).ToString() +
                    " / " +
                    (contentLength / 1024).ToString() +
                    " KB",
                    percent);
            }
        }
    }

    private void ShowSaveProgress(bool visible)
    {
        _saveProgressBar.Visible = visible;
        _saveProgressLabel.Visible = visible;
    }

    private void UpdateSaveProgress(string text, int percent)
    {
        _saveProgressLabel.Text = text;
        _saveProgressBar.Value = Math.Max(
            _saveProgressBar.Minimum,
            Math.Min(_saveProgressBar.Maximum, percent));
        Application.DoEvents();
    }

    /// <summary>按服务器清单保存整个科学点文件成果包。</summary>
    private async Task SaveArtifactsAsync()
    {
        if (string.IsNullOrWhiteSpace(_latestArtifactJobId))
        {
            MessageBox.Show(this, "当前还没有已完成的计算作业。", "ChemSculptor");
            return;
        }

        FolderBrowserDialog dialog = new FolderBrowserDialog();
        dialog.Description = "选择保存计算文件的文件夹";
        dialog.UseDescriptionForTitle = true;

        DialogResult result = dialog.ShowDialog(this);
        if (result != DialogResult.OK)
        {
            dialog.Dispose();
            return;
        }

        string targetDirectory = dialog.SelectedPath;
        dialog.Dispose();
        _saveResultButton.Enabled = false;

        try
        {
            HttpResponseMessage manifestResponse =
                await _http.GetAsync(
                    Endpoint(
                        "/calculations/" +
                        _latestArtifactJobId +
                        "/artifact-manifest"));

            if (!manifestResponse.IsSuccessStatusCode)
            {
                string errorText =
                    await manifestResponse.Content.ReadAsStringAsync();
                AppendMessage("error", "读取成果包清单失败：" + errorText);
                return;
            }

            ScientificArtifactManifestDto? manifest =
                await manifestResponse.Content
                    .ReadFromJsonAsync<ScientificArtifactManifestDto>();

            if (manifest == null || manifest.Points.Count == 0)
            {
                AppendMessage("error", "服务器没有返回科学点文件清单。");
                return;
            }

            if (string.IsNullOrWhiteSpace(manifest.ResultId))
            {
                AppendMessage("error", "成果包清单缺少科学成果标识。");
                return;
            }

            HttpResponseMessage narrativeResponse =
                await _http.GetAsync(
                    Endpoint(
                        "/scientific-results/" +
                        Uri.EscapeDataString(manifest.ResultId) +
                        "/narrative"));

            if (!narrativeResponse.IsSuccessStatusCode)
            {
                string errorText =
                    await narrativeResponse.Content
                        .ReadAsStringAsync();
                AppendMessage(
                    "error",
                    "读取科学数据叙述包失败：" + errorText);
                return;
            }

            ScientificNarrativePackageDto? narrative =
                await narrativeResponse.Content
                    .ReadFromJsonAsync<ScientificNarrativePackageDto>();

            if (narrative == null)
            {
                AppendMessage(
                    "error",
                    "服务器没有返回科学数据叙述包。");
                return;
            }

            string rootJobId = GetSafePathSegment(
                string.IsNullOrWhiteSpace(manifest.RootJobId)
                    ? _latestArtifactJobId
                    : manifest.RootJobId,
                "job");
            string packageDirectory = Path.Combine(
                targetDirectory,
                "scientific-result-" + rootJobId);
            string pointsDirectory = Path.Combine(
                packageDirectory,
                "points");
            string narrativeDirectory = Path.Combine(
                packageDirectory,
                "narrative");
            Directory.CreateDirectory(pointsDirectory);
            Directory.CreateDirectory(narrativeDirectory);

            int downloadedCount = 0;
            int skippedCount = 0;

            for (int pointIndex = 0;
                pointIndex < manifest.Points.Count;
                pointIndex++)
            {
                ScientificArtifactPointDto point =
                    manifest.Points[pointIndex];
                string pointDirectoryName = GetSafePathSegment(
                    point.DirectoryName,
                    "point-" +
                    point.Sequence.ToString("D2"));
                string pointDirectory = Path.Combine(
                    pointsDirectory,
                    pointDirectoryName);
                Directory.CreateDirectory(pointDirectory);

                for (int fileIndex = 0;
                    fileIndex < point.Files.Count;
                    fileIndex++)
                {
                    ScientificArtifactFileDto file =
                        point.Files[fileIndex];

                    if (!file.IsAvailable)
                    {
                        skippedCount++;
                        AppendMessage(
                            "error",
                            "跳过不可用文件：" +
                            pointDirectoryName +
                            "/" +
                            file.DownloadFileName +
                            "；" +
                            file.Error);
                        continue;
                    }

                    string downloadFileName = GetSafePathSegment(
                        file.DownloadFileName,
                        "artifact");
                    HttpResponseMessage fileResponse =
                        await _http.GetAsync(
                            Endpoint(file.DownloadPath));

                    if (!fileResponse.IsSuccessStatusCode)
                    {
                        skippedCount++;
                        string errorText =
                            await fileResponse.Content
                                .ReadAsStringAsync();
                        AppendMessage(
                            "error",
                            "下载失败：" +
                            pointDirectoryName +
                            "/" +
                            downloadFileName +
                            "；" +
                            errorText);
                        continue;
                    }

                    string targetPath = Path.Combine(
                        pointDirectory,
                        downloadFileName);

                    using (FileStream output = new FileStream(
                        targetPath,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.None))
                    {
                        await fileResponse.Content
                            .CopyToAsync(output);
                    }

                    downloadedCount++;
                    AppendMessage(
                        "hint",
                        "已保存：" +
                        Path.GetRelativePath(
                            packageDirectory,
                            targetPath));
                }
            }

            await WriteArtifactManifestAsync(
                packageDirectory,
                manifest);
            await WriteJsonAsync(
                Path.Combine(
                    packageDirectory,
                    "relations.json"),
                narrative.Relations);
            await WriteJsonAsync(
                Path.Combine(
                    packageDirectory,
                    "observables.json"),
                narrative.Observables);

            for (int index = 0;
                index < narrative.Points.Count;
                index++)
            {
                ScientificPointNarrativeDto pointNarrative =
                    narrative.Points[index];
                ScientificArtifactPointDto? manifestPoint =
                    FindManifestPoint(
                        manifest,
                        pointNarrative.PointId);

                if (manifestPoint == null)
                {
                    AppendMessage(
                        "error",
                        "叙述文本没有对应科学点目录：" +
                        pointNarrative.PointId);
                    continue;
                }

                string pointDirectoryName = GetSafePathSegment(
                    manifestPoint.DirectoryName,
                    "point-" +
                    manifestPoint.Sequence.ToString("D2"));
                string pointDirectory = Path.Combine(
                    pointsDirectory,
                    pointDirectoryName);
                Directory.CreateDirectory(pointDirectory);
                await WriteTextAsync(
                    Path.Combine(
                        pointDirectory,
                        "point-summary.txt"),
                    pointNarrative.PointSummary);
                await WriteTextAsync(
                    Path.Combine(
                        pointDirectory,
                        "provenance.txt"),
                    pointNarrative.Provenance);
            }

            await WriteTextAsync(
                Path.Combine(
                    narrativeDirectory,
                    "final-summary.txt"),
                narrative.FinalSummary);
            await WriteTextAsync(
                Path.Combine(
                    narrativeDirectory,
                    "conversation.txt"),
                BuildConversationText(_latestArtifactJobId));
            await WriteTextAsync(
                Path.Combine(
                    narrativeDirectory,
                    "organization.txt"),
                narrative.Organization);

            AppendMessage(
                "system",
                "成果包保存完成：" +
                packageDirectory +
                "；已下载 " +
                downloadedCount.ToString() +
                " 个文件；跳过 " +
                skippedCount.ToString() +
                " 个文件。");
            MessageBox.Show(
                this,
                "成果包已保存到：" +
                Environment.NewLine +
                packageDirectory,
                "ChemSculptor");
        }
        catch (Exception ex)
        {
            AppendMessage("error", "保存成果包失败：" + ex.Message);
        }
        finally
        {
            _saveResultButton.Enabled =
                !string.IsNullOrWhiteSpace(_latestArtifactJobId);
        }
    }

    private static async Task WriteArtifactManifestAsync(
        string packageDirectory,
        ScientificArtifactManifestDto manifest)
    {
        await WriteJsonAsync(
            Path.Combine(
                packageDirectory,
                "artifact-manifest.json"),
            manifest);
    }

    private static async Task WriteJsonAsync<T>(
        string path,
        T value)
    {
        JsonSerializerOptions options =
            new JsonSerializerOptions(
                JsonSerializerDefaults.Web);
        options.WriteIndented = true;
        string json = JsonSerializer.Serialize(
            value,
            options);
        await WriteTextAsync(path, json);
    }

    private static async Task WriteTextAsync(
        string path,
        string text)
    {
        await File.WriteAllTextAsync(
            path,
            text,
            Encoding.UTF8);
    }

    private string BuildConversationText(string jobId)
    {
        ChatSession? session = FindSessionForJob(jobId);

        if (session == null || session.Messages.Count == 0)
        {
            return "当前会话没有可保存的消息。";
        }

        StringBuilder builder = new StringBuilder();

        for (int index = 0;
            index < session.Messages.Count;
            index++)
        {
            ChatMessage message = session.Messages[index];
            builder.Append('[');
            builder.Append(
                message.Timestamp.ToString(
                    "yyyy-MM-dd HH:mm:ss"));
            builder.Append("] ");
            builder.Append(message.Role);
            builder.AppendLine("：");
            builder.AppendLine(message.Text);
            builder.AppendLine();
        }

        return builder.ToString().TrimEnd();
    }

    private ChatSession? FindSessionForJob(string jobId)
    {
        CalculationJobItem? calculation = null;

        if (!string.IsNullOrWhiteSpace(jobId))
        {
            _calculations.TryGetValue(
                jobId,
                out calculation);
        }

        if (calculation != null
            && !string.IsNullOrWhiteSpace(
                calculation.ClientId))
        {
            for (int index = 0;
                index < _sessions.Count;
                index++)
            {
                ChatSession session = _sessions[index];

                if (string.Equals(
                    session.Id,
                    calculation.ClientId,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return session;
                }
            }
        }

        return _activeSession;
    }

    private static ScientificArtifactPointDto? FindManifestPoint(
        ScientificArtifactManifestDto manifest,
        string pointId)
    {
        for (int pointIndex = 0;
            pointIndex < manifest.Points.Count;
            pointIndex++)
        {
            ScientificArtifactPointDto point =
                manifest.Points[pointIndex];
            if (string.Equals(
                point.PointId,
                pointId,
                StringComparison.OrdinalIgnoreCase))
            {
                return point;
            }
        }

        return null;
    }

    private static string GetSafePathSegment(
        string? value,
        string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        string candidate = value.Trim();

        if (candidate == "."
            || candidate == ".."
            || Path.IsPathRooted(candidate)
            || candidate.IndexOfAny(
                Path.GetInvalidFileNameChars()) >= 0
            || !string.Equals(
                candidate,
                Path.GetFileName(candidate),
                StringComparison.Ordinal))
        {
            return fallback;
        }

        return candidate;
    }

    /// <summary>检查是否已选择有效文件，并返回其路径。</summary>
    private bool TryGetSelectedFile(out string filePath)
    {
        if (string.IsNullOrWhiteSpace(_selectedFilePath))
        {
            AppendMessage("error", "请先在顶部选择 txt 文件。");
            filePath = string.Empty;
            return false;
        }

        if (!File.Exists(_selectedFilePath))
        {
            AppendMessage("error", "请先在顶部选择 txt 文件。");
            filePath = string.Empty;
            return false;
        }

        filePath = _selectedFilePath;
        return true;
    }

    /// <summary>根据服务地址和路径拼出完整请求地址。</summary>
    private Uri Endpoint(string path)
    {
        string baseUrl = _serverUrlBox.Text.Trim().TrimEnd('/');
        return new Uri(baseUrl + path, UriKind.Absolute);
    }
}
