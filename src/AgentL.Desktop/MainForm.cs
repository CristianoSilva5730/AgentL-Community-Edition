using System.Text;
using AgentL.Core.Configuration;
using AgentL.Core.Services;

namespace AgentL.Desktop;

public sealed class MainForm : Form
{
    private readonly string _dataRoot;
    private readonly string _configPath;
    private readonly string _workerExePath;
    private readonly string _templatePath;
    private readonly ConfigStore _configStore = new();
    private readonly ProcessController _processController = new();
    private readonly ConfigValidator _validator = new();
    private readonly QueueStatsService _queueStatsService = new();
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly TabControl _settingsTabs = new() { Dock = DockStyle.Fill };
    private readonly TextBox _configEditor = new();
    private readonly DataGridView _eventsGrid = new();
    private readonly TextBox _logsBox = new();
    private readonly TextBox _signalLogBox = new();
    private readonly TextBox _validationBox = new();
    private readonly Label _statusLabel = new();
    private readonly Label _workerLabel = new();
    private readonly Label _queueLabel = new();
    private readonly Label _summaryLabel = new();
    private readonly Label _pathsLabel = new();
    private readonly System.Windows.Forms.Timer _refreshTimer = new();

    private readonly TextBox _opcServerUrl = new();
    private readonly NumericUpDown _opcRetrySeconds = new() { Minimum = 1, Maximum = 300, Value = 5 };
    private readonly NumericUpDown _opcReadTimeoutSeconds = new() { Minimum = 1, Maximum = 300, Value = 10 };
    private readonly TextBox _sqlConnectionString = new();
    private readonly NumericUpDown _sqlCheckIntervalSeconds = new() { Minimum = 1, Maximum = 300, Value = 2 };
    private readonly CheckBox _sqlAutoCreateColumns = new() { Text = "Criar colunas automaticamente quando necessário", AutoSize = true };
    private readonly TextBox _queueDatabasePath = new();
    private readonly NumericUpDown _queueBatchSize = new() { Minimum = 1, Maximum = 10000, Value = 100 };
    private readonly NumericUpDown _queueRetentionDays = new() { Minimum = 1, Maximum = 3650, Value = 15 };
    private readonly NumericUpDown _workerIdleDelayMs = new() { Minimum = 50, Maximum = 60000, Increment = 50, Value = 250 };
    private readonly NumericUpDown _workerHealthLogSeconds = new() { Minimum = 5, Maximum = 3600, Value = 30 };
    private readonly NumericUpDown _workerCooldownMs = new() { Minimum = 0, Maximum = 60000, Increment = 50, Value = 300 };
    private readonly NumericUpDown _guiRefreshIntervalMs = new() { Minimum = 1000, Maximum = 600000, Increment = 500, Value = 5000 };
    private readonly ComboBox _guiTheme = new();
    private readonly TextBox _plcYearTagConfig = new();
    private readonly TextBox _plcMonthTagConfig = new();
    private readonly TextBox _plcDayTagConfig = new();
    private readonly TextBox _plcHourTagConfig = new();
    private readonly TextBox _plcMinuteTagConfig = new();
    private readonly TextBox _plcSecondTagConfig = new();
    private readonly CheckBox _plcClockValuesAreBcd = new() { Text = "Valores do relógio PLC em BCD", Checked = true, AutoSize = true };
    private readonly MaskedTextBox _shift1Start = new() { Mask = "00:00:00", Text = "000000" };
    private readonly MaskedTextBox _shift1End = new() { Mask = "00:00:00", Text = "080000" };
    private readonly MaskedTextBox _shift2Start = new() { Mask = "00:00:00", Text = "080000" };
    private readonly MaskedTextBox _shift2End = new() { Mask = "00:00:00", Text = "160000" };
    private readonly MaskedTextBox _shift3Start = new() { Mask = "00:00:00", Text = "160000" };
    private readonly MaskedTextBox _shift3End = new() { Mask = "00:00:00", Text = "000000" };
    private readonly Label _clockPreviewLabel = new() { AutoSize = true };
    private DateTime _lastClockProbeUtc = DateTime.MinValue;
    private DateTime _lastLogsRefreshUtc = DateTime.MinValue;
    private string _lastPlcClockText = "não consultado";
    private bool _clockProbeInFlight;

    private readonly TagAddressResolver _tagAddressResolver = new(new OpcTagParser());
    private readonly OpcTagTestService _opcTagTestService;
    private RootConfig _currentConfig = new();

    public MainForm()
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        _dataRoot = Path.Combine(programData, "AgentL");
        _configPath = Environment.GetEnvironmentVariable("AGENTL_CONFIG") ?? Path.Combine(_dataRoot, "config.json");
        _workerExePath = ResolveWorkerPath();
        _templatePath = ResolveTemplatePath();
        _opcTagTestService = new OpcTagTestService(_tagAddressResolver);

        Text = "Central do AgentL";
        Width = 1360;
        Height = 900;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;

        _guiTheme.DropDownStyle = ComboBoxStyle.DropDownList;
        _guiTheme.Items.AddRange(new object[] { "default", "claro", "escuro" });
        _guiTheme.SelectedIndex = 0;
        _sqlConnectionString.Multiline = true;
        _sqlConnectionString.Height = 90;
        _sqlConnectionString.ScrollBars = ScrollBars.Vertical;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(BuildTopBar(), 0, 0);
        root.Controls.Add(_tabs, 0, 1);
        root.Controls.Add(BuildBottomBar(), 0, 2);
        Controls.Add(root);

        BuildDashboardTab();
        BuildEventsTab();
        BuildConfigTab();
        BuildLogsTab();

        _refreshTimer.Interval = 5000;
        _refreshTimer.Tick += (_, _) =>
        {
            try
            {
                RefreshDashboard();
                MaybeRefreshLogs();
                _ = RefreshClockPreviewAsync();
            }
            catch (Exception ex)
            {
                _statusLabel.Text = "Falha ao atualizar painel automaticamente: " + ex.Message;
            }
        };

        Load += (_, _) =>
        {
            LoadConfig();
            BeginInvoke(async () => await RefreshClockPreviewAsync());
            _refreshTimer.Start();
        };
    }

    private Control BuildTopBar()
    {
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 8)
        };

        toolbar.Controls.Add(MakeButton("Carregar configuração", (_, _) => LoadConfig()));
        toolbar.Controls.Add(MakeButton("Salvar configuração", (_, _) => SaveCurrentConfig()));
        toolbar.Controls.Add(MakeButton("Importar configuração antiga", (_, _) => ImportLegacyConfig()));
        toolbar.Controls.Add(MakeButton("Validar estrutura", (_, _) => RefreshValidation()));
        toolbar.Controls.Add(MakeButton("Iniciar worker", async (_, _) => await StartWorkerAsync()));
        toolbar.Controls.Add(MakeButton("Parar worker", async (_, _) => await StopWorkerAsync()));
        toolbar.Controls.Add(MakeButton("Atualizar painel", (_, _) => { RefreshDashboard(); RefreshLogs(); }));
        toolbar.Controls.Add(MakeButton("Abrir pasta de logs", (_, _) => OpenFolder(Path.Combine(_dataRoot, "logs"))));
        toolbar.Controls.Add(MakeButton("Abrir pasta de dados", (_, _) => OpenFolder(Path.Combine(_dataRoot, "data"))));

        return toolbar;
    }

    private Control BuildBottomBar()
    {
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.AutoSize = true;
        _statusLabel.Text = "Pronto.";
        _statusLabel.Padding = new Padding(4, 10, 4, 0);
        return _statusLabel;
    }

    private void BuildDashboardTab()
    {
        var page = new TabPage("Visão geral");
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _workerLabel.AutoSize = true;
        _queueLabel.AutoSize = true;
        _summaryLabel.AutoSize = true;
        _pathsLabel.AutoSize = true;

        var infoPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            AutoSize = true,
            Padding = new Padding(10),
            BackColor = Color.WhiteSmoke
        };
        infoPanel.Controls.Add(_workerLabel, 0, 0);
        infoPanel.Controls.Add(_queueLabel, 0, 1);
        infoPanel.Controls.Add(_summaryLabel, 0, 2);
        infoPanel.Controls.Add(_pathsLabel, 0, 3);

        _validationBox.Dock = DockStyle.Fill;
        _validationBox.Multiline = true;
        _validationBox.ReadOnly = true;
        _validationBox.ScrollBars = ScrollBars.Vertical;
        _validationBox.Font = new Font("Consolas", 10f);

        layout.Controls.Add(new Label
        {
            Text = "Painel da versão reescrita. Mantendo a funcionalidade do sistema original, mas com menos carga em disco e separação entre interface e worker.",
            AutoSize = true,
            Padding = new Padding(0, 0, 0, 10)
        }, 0, 0);
        layout.Controls.Add(infoPanel, 0, 1);
        layout.Controls.Add(new Label { Text = "Validação da configuração", AutoSize = true, Padding = new Padding(0, 10, 0, 6) }, 0, 2);
        layout.Controls.Add(_validationBox, 0, 3);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(layout);
        page.Controls.Add(scroller);
        _tabs.TabPages.Add(page);
    }

    private void BuildEventsTab()
    {
        var page = new TabPage("Eventos");
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        toolbar.Controls.Add(MakeButton("Novo evento", (_, _) => AddEvent()));
        toolbar.Controls.Add(MakeButton("Editar evento", (_, _) => EditSelectedEvent()));
        toolbar.Controls.Add(MakeButton("Duplicar", (_, _) => DuplicateSelectedEvent()));
        toolbar.Controls.Add(MakeButton("Excluir", (_, _) => DeleteSelectedEvent()));
        toolbar.Controls.Add(MakeButton("Atualizar grade", (_, _) => BindEvents()));

        _eventsGrid.Dock = DockStyle.Fill;
        _eventsGrid.ReadOnly = true;
        _eventsGrid.AllowUserToAddRows = false;
        _eventsGrid.AllowUserToDeleteRows = false;
        _eventsGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _eventsGrid.MultiSelect = false;
        _eventsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _eventsGrid.RowHeadersVisible = false;
        _eventsGrid.BackgroundColor = Color.White;
        _eventsGrid.DoubleClick += (_, _) => EditSelectedEvent();

        root.Controls.Add(toolbar, 0, 0);
        root.Controls.Add(_eventsGrid, 0, 1);
        page.Controls.Add(root);
        _tabs.TabPages.Add(page);
    }

    private void BuildConfigTab()
    {
        var page = new TabPage("Configuração");
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var intro = new Label
        {
            Text = "Configure OPC, banco SQL, fila e tempos do sistema por formulário. O JSON continua disponível na aba avançada para ajustes especiais.",
            AutoSize = true,
            Padding = new Padding(0, 0, 0, 10)
        };

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        toolbar.Controls.Add(MakeButton("Aplicar formulário", (_, _) => ApplyVisualConfig()));
        toolbar.Controls.Add(MakeButton("Atualizar JSON", (_, _) => RefreshConfigEditorFromCurrent()));
        toolbar.Controls.Add(MakeButton("Aplicar JSON avançado", (_, _) => ApplyEditorToCurrentConfig()));
        toolbar.Controls.Add(MakeButton("Exportar JSON", (_, _) => ExportConfigJson()));

        _settingsTabs.TabPages.Add(BuildConnectionsPage());
        _settingsTabs.TabPages.Add(BuildFlowPage());
        _settingsTabs.TabPages.Add(BuildTimePage());
        _settingsTabs.TabPages.Add(BuildAdvancedJsonPage());

        root.Controls.Add(intro, 0, 0);
        root.Controls.Add(toolbar, 0, 1);
        root.Controls.Add(_settingsTabs, 0, 2);
        page.Controls.Add(root);
        _tabs.TabPages.Add(page);
    }

    private TabPage BuildConnectionsPage()
    {
        var page = new TabPage("Conexões");
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var opcGroup = new GroupBox
        {
            Text = "Servidor OPC",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var opcLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            AutoSize = true
        };
        opcLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        opcLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        opcLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        opcLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        opcLayout.Controls.Add(new Label { Text = "Endereço do servidor OPC", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        opcLayout.Controls.Add(_opcServerUrl, 1, 0);
        opcLayout.Controls.Add(new Label { Text = "Tentativas (s)", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        opcLayout.Controls.Add(_opcRetrySeconds, 3, 0);
        opcLayout.Controls.Add(new Label { Text = "Tempo limite de leitura (s)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        opcLayout.Controls.Add(_opcReadTimeoutSeconds, 1, 1);
        var opcHint = new Label
        {
            Text = "Exemplo: opc.tcp://SERVIDOR-OPC:55101",
            AutoSize = true,
            ForeColor = Color.DimGray,
            Padding = new Padding(0, 8, 0, 0)
        };
        opcLayout.Controls.Add(opcHint, 0, 2);
        opcLayout.SetColumnSpan(opcHint, 4);
        _opcServerUrl.Dock = DockStyle.Fill;
        opcGroup.Controls.Add(opcLayout);

        var sqlGroup = new GroupBox
        {
            Text = "Banco SQL",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var sqlLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            AutoSize = true
        };
        sqlLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        sqlLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sqlLayout.Controls.Add(new Label { Text = "Connection string", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        sqlLayout.Controls.Add(_sqlConnectionString, 1, 0);
        sqlLayout.Controls.Add(new Label { Text = "Verificar fila a cada (s)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        sqlLayout.Controls.Add(_sqlCheckIntervalSeconds, 1, 1);
        sqlLayout.Controls.Add(_sqlAutoCreateColumns, 1, 2);
        var sqlHint = new Label
        {
            Text = "Exemplo: Server=SEU-SQL;Database=SEU_BANCO;User ID=USUARIO;Password=SENHA;TrustServerCertificate=True;Encrypt=False",
            AutoSize = true,
            ForeColor = Color.DimGray,
            Padding = new Padding(0, 8, 0, 0)
        };
        sqlLayout.Controls.Add(sqlHint, 0, 3);
        sqlLayout.SetColumnSpan(sqlHint, 2);
        _sqlConnectionString.Dock = DockStyle.Fill;
        sqlGroup.Controls.Add(sqlLayout);

        layout.Controls.Add(opcGroup, 0, 0);
        layout.Controls.Add(sqlGroup, 0, 1);
        page.Controls.Add(new Panel { Dock = DockStyle.Fill, AutoScroll = true, Controls = { layout } });
        return page;
    }

    private TabPage BuildFlowPage()
    {
        var page = new TabPage("Fila e desempenho");
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(8)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var queueGroup = new GroupBox
        {
            Text = "Fila local",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var queueLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            AutoSize = true
        };
        queueLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        queueLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        queueLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        queueLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        queueLayout.Controls.Add(new Label { Text = "Banco da fila (SQLite)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        queueLayout.Controls.Add(_queueDatabasePath, 1, 0);
        queueLayout.Controls.Add(new Label { Text = "Lote máximo", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        queueLayout.Controls.Add(_queueBatchSize, 3, 0);
        queueLayout.Controls.Add(new Label { Text = "Retenção de histórico (dias)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        queueLayout.Controls.Add(_queueRetentionDays, 1, 1);
        _queueDatabasePath.Dock = DockStyle.Fill;
        queueGroup.Controls.Add(queueLayout);

        var workerGroup = new GroupBox
        {
            Text = "Worker",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var workerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            AutoSize = true
        };
        workerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        workerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        workerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        workerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        workerLayout.Controls.Add(new Label { Text = "Espera quando ocioso (ms)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        workerLayout.Controls.Add(_workerIdleDelayMs, 1, 0);
        workerLayout.Controls.Add(new Label { Text = "Log de saúde a cada (s)", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        workerLayout.Controls.Add(_workerHealthLogSeconds, 3, 0);
        workerLayout.Controls.Add(new Label { Text = "Respiro entre ciclos (ms)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        workerLayout.Controls.Add(_workerCooldownMs, 1, 1);
        workerGroup.Controls.Add(workerLayout);

        var guiGroup = new GroupBox
        {
            Text = "Interface",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var guiLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            AutoSize = true
        };
        guiLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        guiLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        guiLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        guiLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        guiLayout.Controls.Add(new Label { Text = "Atualização automática (ms)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        guiLayout.Controls.Add(_guiRefreshIntervalMs, 1, 0);
        guiLayout.Controls.Add(new Label { Text = "Tema", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        guiLayout.Controls.Add(_guiTheme, 3, 0);
        guiGroup.Controls.Add(guiLayout);

        layout.Controls.Add(queueGroup, 0, 0);
        layout.Controls.Add(workerGroup, 0, 1);
        layout.Controls.Add(guiGroup, 0, 2);
        page.Controls.Add(new Panel { Dock = DockStyle.Fill, AutoScroll = true, Controls = { layout } });
        return page;
    }


    private TabPage BuildTimePage()
    {
        var page = new TabPage("Tempo e turnos");
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(8)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var clockGroup = new GroupBox
        {
            Text = "Relógio PLC global",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var clockLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            AutoSize = true
        };
        clockLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        clockLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        clockLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        clockLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        clockLayout.Controls.Add(new Label { Text = "Ano PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        clockLayout.Controls.Add(_plcYearTagConfig, 1, 0);
        clockLayout.Controls.Add(new Label { Text = "Mês PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        clockLayout.Controls.Add(_plcMonthTagConfig, 3, 0);
        clockLayout.Controls.Add(new Label { Text = "Dia PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        clockLayout.Controls.Add(_plcDayTagConfig, 1, 1);
        clockLayout.Controls.Add(new Label { Text = "Hora PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 1);
        clockLayout.Controls.Add(_plcHourTagConfig, 3, 1);
        clockLayout.Controls.Add(new Label { Text = "Minuto PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        clockLayout.Controls.Add(_plcMinuteTagConfig, 1, 2);
        clockLayout.Controls.Add(new Label { Text = "Segundo PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 2);
        clockLayout.Controls.Add(_plcSecondTagConfig, 3, 2);
        clockLayout.Controls.Add(_plcClockValuesAreBcd, 0, 3);
        clockLayout.SetColumnSpan(_plcClockValuesAreBcd, 4);
        clockLayout.Controls.Add(_clockPreviewLabel, 0, 4);
        clockLayout.SetColumnSpan(_clockPreviewLabel, 4);
        _clockPreviewLabel.Padding = new Padding(0, 8, 0, 0);
        _clockPreviewLabel.Text = "Hora do sistema e hora do PLC aparecerão aqui após atualizar o painel.";
        foreach (var tb in new[] { _plcYearTagConfig, _plcMonthTagConfig, _plcDayTagConfig, _plcHourTagConfig, _plcMinuteTagConfig, _plcSecondTagConfig }) tb.Dock = DockStyle.Fill;
        clockGroup.Controls.Add(clockLayout);

        var shiftsGroup = new GroupBox
        {
            Text = "Horários fixos de turno",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var shiftsLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            AutoSize = true
        };
        shiftsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        shiftsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        shiftsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        shiftsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        shiftsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        shiftsLayout.Controls.Add(new Label { Text = "Turno", AutoSize = true }, 0, 0);
        shiftsLayout.Controls.Add(new Label { Text = "Início", AutoSize = true }, 1, 0);
        shiftsLayout.Controls.Add(new Label { Text = "Fim", AutoSize = true }, 2, 0);
        shiftsLayout.Controls.Add(new Label { Text = "Turno", AutoSize = true }, 0, 1);
        shiftsLayout.Controls.Add(_shift1Start, 1, 1);
        shiftsLayout.Controls.Add(_shift1End, 2, 1);
        shiftsLayout.Controls.Add(new Label { Text = "1º turno", AutoSize = true }, 3, 1);
        shiftsLayout.Controls.Add(new Label { Text = "Turno", AutoSize = true }, 0, 2);
        shiftsLayout.Controls.Add(_shift2Start, 1, 2);
        shiftsLayout.Controls.Add(_shift2End, 2, 2);
        shiftsLayout.Controls.Add(new Label { Text = "2º turno", AutoSize = true }, 3, 2);
        shiftsLayout.Controls.Add(new Label { Text = "Turno", AutoSize = true }, 0, 3);
        shiftsLayout.Controls.Add(_shift3Start, 1, 3);
        shiftsLayout.Controls.Add(_shift3End, 2, 3);
        shiftsLayout.Controls.Add(new Label { Text = "3º turno", AutoSize = true }, 3, 3);
        shiftsGroup.Controls.Add(shiftsLayout);

        var info = new Label
        {
            Text = "Use o relógio PLC global para todos os eventos baseados em plc_time. Nos gatilhos por tempo, selecione fim de turno específico ou final de cada turno.",
            AutoSize = true,
            Padding = new Padding(0, 8, 0, 0)
        };

        layout.Controls.Add(clockGroup, 0, 0);
        layout.Controls.Add(shiftsGroup, 0, 1);
        layout.Controls.Add(info, 0, 2);
        page.Controls.Add(new Panel { Dock = DockStyle.Fill, AutoScroll = true, Controls = { layout } });
        return page;
    }

    private static string NormalizeMaskedTime(string value, string fallback)
    {
        if (TimeSpan.TryParse(value, out var ts))
        {
            return ts.ToString(@"hh\:mm\:ss");
        }

        return fallback;
    }

    private List<ShiftConfig> ReadVisualShifts()
        => new()
        {
            new ShiftConfig { Id = 1, Name = "1º Turno", StartTime = NormalizeMaskedTime(_shift1Start.Text, "00:00:00"), EndTime = NormalizeMaskedTime(_shift1End.Text, "08:00:00"), Enabled = true },
            new ShiftConfig { Id = 2, Name = "2º Turno", StartTime = NormalizeMaskedTime(_shift2Start.Text, "08:00:00"), EndTime = NormalizeMaskedTime(_shift2End.Text, "16:00:00"), Enabled = true },
            new ShiftConfig { Id = 3, Name = "3º Turno", StartTime = NormalizeMaskedTime(_shift3Start.Text, "16:00:00"), EndTime = NormalizeMaskedTime(_shift3End.Text, "00:00:00"), Enabled = true }
        };

    private async Task RefreshClockPreviewAsync()
    {
        var systemNow = DateTime.Now;
        var clock = _currentConfig.AgentL.PlcClock;
        var plcConfigured = !string.IsNullOrWhiteSpace(clock.YearTag)
            && !string.IsNullOrWhiteSpace(clock.MonthTag)
            && !string.IsNullOrWhiteSpace(clock.DayTag)
            && !string.IsNullOrWhiteSpace(clock.HourTag)
            && !string.IsNullOrWhiteSpace(clock.MinuteTag)
            && !string.IsNullOrWhiteSpace(clock.SecondTag);

        if (!plcConfigured)
        {
            _lastPlcClockText = "não configurado";
            _clockPreviewLabel.Text = $"Hora sistema: {systemNow:dd/MM/yyyy HH:mm:ss} | Hora PLC: {_lastPlcClockText}";
            return;
        }

        _clockPreviewLabel.Text = $"Hora sistema: {systemNow:dd/MM/yyyy HH:mm:ss} | Hora PLC: {_lastPlcClockText}";

        if (_clockProbeInFlight)
        {
            return;
        }

        if (_tabs.SelectedTab?.Text is not "Configuração")
        {
            return;
        }

        if (DateTime.UtcNow - _lastClockProbeUtc < TimeSpan.FromSeconds(20))
        {
            return;
        }

        _clockProbeInFlight = true;
        _lastClockProbeUtc = DateTime.UtcNow;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            var plcTime = await _opcTagTestService.ProbePlcClockAsync(_currentConfig, clock, _dataRoot, cts.Token);
            _lastPlcClockText = plcTime?.ToString("dd/MM/yyyy HH:mm:ss") ?? "indisponível";
        }
        catch (OperationCanceledException)
        {
            _lastPlcClockText = "timeout";
        }
        catch (Exception ex)
        {
            _lastPlcClockText = "indisponível (" + ex.Message + ")";
        }
        finally
        {
            _clockProbeInFlight = false;
            if (!IsDisposed)
            {
                _clockPreviewLabel.Text = $"Hora sistema: {DateTime.Now:dd/MM/yyyy HH:mm:ss} | Hora PLC: {_lastPlcClockText}";
            }
        }
    }

    private static int ParseClockValueLocal(string? text, bool isBcd)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("Valor de relógio PLC ausente.");
        var raw = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToInt32(text, 16) : Convert.ToInt32(text);
        return isBcd ? ((raw >> 4) * 10) + (raw & 0x0F) : raw;
    }

    private static int NormalizeYearLocal(int year) => year < 100 ? 2000 + year : year;

    private static string GuessAddressMode(string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId)) return "legacy_siemens";
        if (tagId.Contains("ns=", StringComparison.OrdinalIgnoreCase)) return "node_id";
        if (tagId.Contains('/')) return "browse_path";
        return "legacy_siemens";
    }

    private static string? ExtractAccessName(string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId) || !tagId.StartsWith("[")) return null;
        var end = tagId.IndexOf(']');
        return end > 1 ? tagId.Substring(1, end - 1) : null;
    }

    private static string? ExtractLegacy(string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId)) return null;
        if (tagId.StartsWith("["))
        {
            var end = tagId.IndexOf(']');
            return end >= 0 && end + 1 < tagId.Length ? tagId[(end + 1)..] : tagId;
        }
        return tagId;
    }

    private static bool LooksLikeNodeId(string? tagId) => !string.IsNullOrWhiteSpace(tagId) && tagId.Contains("ns=", StringComparison.OrdinalIgnoreCase);
    private static bool LooksLikeBrowsePath(string? tagId) => !string.IsNullOrWhiteSpace(tagId) && tagId.Contains('/');

    private TabPage BuildAdvancedJsonPage()
    {
        var page = new TabPage("JSON avançado");
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        root.Controls.Add(new Label
        {
            Text = "Use esta área apenas quando precisar de um ajuste avançado. Depois clique em 'Aplicar JSON avançado'.",
            AutoSize = true,
            Padding = new Padding(0, 0, 0, 8)
        }, 0, 0);

        _configEditor.Dock = DockStyle.Fill;
        _configEditor.Multiline = true;
        _configEditor.ScrollBars = ScrollBars.Both;
        _configEditor.WordWrap = false;
        _configEditor.AcceptsTab = true;
        _configEditor.Font = new Font("Consolas", 10.5f);

        root.Controls.Add(_configEditor, 0, 1);
        page.Controls.Add(root);
        return page;
    }

    private void BuildLogsTab()
    {
        var page = new TabPage("Logs");
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        toolbar.Controls.Add(MakeButton("Atualizar logs", (_, _) => RefreshLogs()));
        toolbar.Controls.Add(MakeButton("Limpar visualização", (_, _) => { _logsBox.Clear(); _signalLogBox.Clear(); }));

        var splitter = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterDistance = 260
        };

        _logsBox.Dock = DockStyle.Fill;
        _logsBox.Multiline = true;
        _logsBox.ReadOnly = true;
        _logsBox.ScrollBars = ScrollBars.Both;
        _logsBox.WordWrap = false;
        _logsBox.Font = new Font("Consolas", 10f);

        _signalLogBox.Dock = DockStyle.Fill;
        _signalLogBox.Multiline = true;
        _signalLogBox.ReadOnly = true;
        _signalLogBox.ScrollBars = ScrollBars.Both;
        _signalLogBox.WordWrap = false;
        _signalLogBox.Font = new Font("Consolas", 10f);

        var generalPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        generalPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        generalPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        generalPanel.Controls.Add(new Label { Text = "Log geral do worker", AutoSize = true, Padding = new Padding(0, 0, 0, 6) }, 0, 0);
        generalPanel.Controls.Add(_logsBox, 0, 1);

        var signalPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        signalPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        signalPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        signalPanel.Controls.Add(new Label { Text = "Log consolidado dos sinais já saídos da fila", AutoSize = true, Padding = new Padding(0, 0, 0, 6) }, 0, 0);
        signalPanel.Controls.Add(_signalLogBox, 0, 1);

        splitter.Panel1.Controls.Add(generalPanel);
        splitter.Panel2.Controls.Add(signalPanel);

        root.Controls.Add(toolbar, 0, 0);
        root.Controls.Add(splitter, 0, 1);
        page.Controls.Add(root);
        _tabs.TabPages.Add(page);
    }

    private Button MakeButton(string text, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Padding = new Padding(10, 6, 10, 6),
            Margin = new Padding(0, 0, 8, 8)
        };
        button.Click += onClick;
        return button;
    }

    private void LoadConfig()
    {
        Directory.CreateDirectory(_dataRoot);
        if (!File.Exists(_configPath) && File.Exists(_templatePath))
        {
            File.Copy(_templatePath, _configPath);
        }

        _currentConfig = _configStore.Load(_configPath);
        LoadVisualConfigFromCurrent();
        RefreshConfigEditorFromCurrent();
        _refreshTimer.Interval = Math.Max(1000, _currentConfig.AgentL.Gui.AutoRefreshIntervalMs);
        BindEvents();
        RefreshDashboard();
        RefreshLogs();
        _statusLabel.Text = "Configuração carregada.";
    }

    private void SaveCurrentConfig()
    {
        try
        {
            ApplyVisualConfigToCurrent();
            _configStore.Save(_configPath, _currentConfig);
            RefreshConfigEditorFromCurrent();
            _refreshTimer.Interval = Math.Max(1000, _currentConfig.AgentL.Gui.AutoRefreshIntervalMs);
            RefreshDashboard();
            _statusLabel.Text = "Configuração salva com sucesso.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Erro ao salvar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ApplyVisualConfig()
    {
        try
        {
            ApplyVisualConfigToCurrent();
            RefreshConfigEditorFromCurrent();
            RefreshDashboard();
            _statusLabel.Text = "Formulário aplicado na memória.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Configuração inválida", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ApplyEditorToCurrentConfig()
    {
        try
        {
            _currentConfig = _configStore.LoadFromJson(_configEditor.Text);
            LoadVisualConfigFromCurrent();
            BindEvents();
            RefreshDashboard();
            _statusLabel.Text = "JSON avançado aplicado na memória.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "JSON inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void RefreshConfigEditorFromCurrent()
    {
        _configEditor.Text = _configStore.Serialize(_currentConfig);
    }

    private void LoadVisualConfigFromCurrent()
    {
        _opcServerUrl.Text = _currentConfig.AgentL.Opc.ServerUrl;
        _opcRetrySeconds.Value = ClampToNumeric(_currentConfig.AgentL.Opc.ConnectRetrySeconds, _opcRetrySeconds);
        _opcReadTimeoutSeconds.Value = ClampToNumeric(_currentConfig.AgentL.Opc.ReadTimeoutSeconds, _opcReadTimeoutSeconds);

        _sqlConnectionString.Text = _currentConfig.AgentL.Sql.ConnectionString;
        _sqlCheckIntervalSeconds.Value = ClampToNumeric(_currentConfig.AgentL.Sql.CheckIntervalSeconds, _sqlCheckIntervalSeconds);
        _sqlAutoCreateColumns.Checked = _currentConfig.AgentL.Sql.AutoCreateColumns;

        _queueDatabasePath.Text = _currentConfig.AgentL.Queue.DatabasePath;
        _queueBatchSize.Value = ClampToNumeric(_currentConfig.AgentL.Queue.MaxBatchSize, _queueBatchSize);
        _queueRetentionDays.Value = ClampToNumeric(_currentConfig.AgentL.Queue.RetentionDays, _queueRetentionDays);

        _workerIdleDelayMs.Value = ClampToNumeric(_currentConfig.AgentL.Worker.IdleDelayMs, _workerIdleDelayMs);
        _workerHealthLogSeconds.Value = ClampToNumeric(_currentConfig.AgentL.Worker.HealthLogSeconds, _workerHealthLogSeconds);
        _workerCooldownMs.Value = ClampToNumeric(_currentConfig.AgentL.Worker.CooldownMs, _workerCooldownMs);

        _guiRefreshIntervalMs.Value = ClampToNumeric(_currentConfig.AgentL.Gui.AutoRefreshIntervalMs, _guiRefreshIntervalMs);
        _plcYearTagConfig.Text = _currentConfig.AgentL.PlcClock.YearTag ?? string.Empty;
        _plcMonthTagConfig.Text = _currentConfig.AgentL.PlcClock.MonthTag ?? string.Empty;
        _plcDayTagConfig.Text = _currentConfig.AgentL.PlcClock.DayTag ?? string.Empty;
        _plcHourTagConfig.Text = _currentConfig.AgentL.PlcClock.HourTag ?? string.Empty;
        _plcMinuteTagConfig.Text = _currentConfig.AgentL.PlcClock.MinuteTag ?? string.Empty;
        _plcSecondTagConfig.Text = _currentConfig.AgentL.PlcClock.SecondTag ?? string.Empty;
        _plcClockValuesAreBcd.Checked = _currentConfig.AgentL.PlcClock.ValuesAreBcd;
        var shifts = _currentConfig.AgentL.Shifts.OrderBy(s => s.Id).ToList();
        if (shifts.Count > 0) { _shift1Start.Text = shifts[0].StartTime.Replace(":", string.Empty); _shift1End.Text = shifts[0].EndTime.Replace(":", string.Empty); }
        if (shifts.Count > 1) { _shift2Start.Text = shifts[1].StartTime.Replace(":", string.Empty); _shift2End.Text = shifts[1].EndTime.Replace(":", string.Empty); }
        if (shifts.Count > 2) { _shift3Start.Text = shifts[2].StartTime.Replace(":", string.Empty); _shift3End.Text = shifts[2].EndTime.Replace(":", string.Empty); }
        var theme = string.IsNullOrWhiteSpace(_currentConfig.AgentL.Gui.Theme) ? "default" : _currentConfig.AgentL.Gui.Theme;
        if (!_guiTheme.Items.Contains(theme))
        {
            _guiTheme.Items.Add(theme);
        }
        _guiTheme.SelectedItem = theme;
    }

    private void ApplyVisualConfigToCurrent()
    {
        if (string.IsNullOrWhiteSpace(_opcServerUrl.Text))
        {
            throw new InvalidOperationException("Informe o endereço do servidor OPC.");
        }

        if (string.IsNullOrWhiteSpace(_sqlConnectionString.Text))
        {
            throw new InvalidOperationException("Informe a connection string do banco SQL.");
        }

        if (string.IsNullOrWhiteSpace(_queueDatabasePath.Text))
        {
            throw new InvalidOperationException("Informe o caminho do banco da fila local.");
        }

        _currentConfig = new RootConfig
        {
            AgentL = new AgentLConfig
            {
                Opc = new OpcConfig
                {
                    ServerUrl = _opcServerUrl.Text.Trim(),
                    ConnectRetrySeconds = (int)_opcRetrySeconds.Value,
                    ReadTimeoutSeconds = (int)_opcReadTimeoutSeconds.Value
                },
                Sql = new SqlConfig
                {
                    ConnectionString = _sqlConnectionString.Text.Trim(),
                    CheckIntervalSeconds = (int)_sqlCheckIntervalSeconds.Value,
                    AutoCreateColumns = _sqlAutoCreateColumns.Checked
                },
                Queue = new QueueConfig
                {
                    DatabasePath = _queueDatabasePath.Text.Trim(),
                    MaxBatchSize = (int)_queueBatchSize.Value,
                    RetentionDays = (int)_queueRetentionDays.Value
                },
                Worker = new WorkerConfig
                {
                    IdleDelayMs = (int)_workerIdleDelayMs.Value,
                    HealthLogSeconds = (int)_workerHealthLogSeconds.Value,
                    CooldownMs = (int)_workerCooldownMs.Value
                },
                Gui = new GuiConfig
                {
                    Theme = _guiTheme.SelectedItem?.ToString() ?? "default",
                    AutoRefreshIntervalMs = (int)_guiRefreshIntervalMs.Value
                },
                PlcClock = new PlcClockConfig
                {
                    YearTag = NullIfWhiteSpace(_plcYearTagConfig.Text),
                    MonthTag = NullIfWhiteSpace(_plcMonthTagConfig.Text),
                    DayTag = NullIfWhiteSpace(_plcDayTagConfig.Text),
                    HourTag = NullIfWhiteSpace(_plcHourTagConfig.Text),
                    MinuteTag = NullIfWhiteSpace(_plcMinuteTagConfig.Text),
                    SecondTag = NullIfWhiteSpace(_plcSecondTagConfig.Text),
                    ValuesAreBcd = _plcClockValuesAreBcd.Checked
                },
                Shifts = ReadVisualShifts(),
                Events = _currentConfig.AgentL.Events.ToList()
            }
        };
    }

    private void BindEvents()
    {
        var rows = _currentConfig.AgentL.Events
            .Select(ev => new EventGridRow
            {
                EventId = ev.EventId,
                Ativo = ev.IsActive,
                Tipo = ev.Trigger.Type,
                Tabela = ev.TargetTable,
                Tags = ev.DataTags.Count,
                Mapeamentos = ev.ColumnMapping.Count,
                Descricao = ev.Description
            })
            .OrderBy(ev => ev.EventId)
            .ToList();

        _eventsGrid.DataSource = rows;
        if (_eventsGrid.Columns.Count > 0)
        {
            _eventsGrid.Columns[nameof(EventGridRow.EventId)]!.HeaderText = "Evento";
            _eventsGrid.Columns[nameof(EventGridRow.Ativo)]!.HeaderText = "Ativo";
            _eventsGrid.Columns[nameof(EventGridRow.Tipo)]!.HeaderText = "Tipo de gatilho";
            _eventsGrid.Columns[nameof(EventGridRow.Tabela)]!.HeaderText = "Tabela SQL";
            _eventsGrid.Columns[nameof(EventGridRow.Tags)]!.HeaderText = "Tags";
            _eventsGrid.Columns[nameof(EventGridRow.Mapeamentos)]!.HeaderText = "Mapeamentos";
            _eventsGrid.Columns[nameof(EventGridRow.Descricao)]!.HeaderText = "Descrição";
        }
    }

    private void RefreshDashboard()
    {
        var queueStats = _queueStatsService.Read(_currentConfig.AgentL.Queue.DatabasePath);
        var activeEvents = _currentConfig.AgentL.Events.Count(e => e.IsActive);
        var totalEvents = _currentConfig.AgentL.Events.Count;
        var issues = _validator.Validate(_currentConfig);

        _workerLabel.Text = _processController.DescribeStatus();
        _queueLabel.Text = $"Fila SQLite: pendentes={queueStats.Pending} | processados={queueStats.Processed} | tentativas com falha={queueStats.FailedAttempts} | total={queueStats.Total}";
        _summaryLabel.Text = $"Eventos: {activeEvents} ativos de {totalEvents} | atualização da interface: {_currentConfig.AgentL.Gui.AutoRefreshIntervalMs} ms";
        _pathsLabel.Text = $"Configuração: {_configPath}{Environment.NewLine}Worker: {_workerExePath}{Environment.NewLine}Queue DB: {queueStats.DatabasePath}{Environment.NewLine}Logs: {Path.Combine(_dataRoot, "logs")}{Environment.NewLine}Log consolidado: {Path.Combine(_dataRoot, "logs", "processed-signals.log")}";

        _validationBox.Text = issues.Count == 0
            ? "Nenhum problema estrutural encontrado na configuração."
            : string.Join(Environment.NewLine, issues.Select(x => $"- {x}"));
    }

    private void RefreshValidation()
    {
        try
        {
            ApplyVisualConfigToCurrent();
            RefreshConfigEditorFromCurrent();
            RefreshDashboard();
            _statusLabel.Text = "Estrutura validada.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Falha na validação", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }


    private void MaybeRefreshLogs()
    {
        if (_tabs.SelectedTab?.Text is not "Logs")
        {
            return;
        }

        if (DateTime.UtcNow - _lastLogsRefreshUtc < TimeSpan.FromSeconds(15))
        {
            return;
        }

        _lastLogsRefreshUtc = DateTime.UtcNow;
        RefreshLogs();
    }

    private void RefreshLogs()
    {
        try
        {
            var logsDir = Path.Combine(_dataRoot, "logs");
            Directory.CreateDirectory(logsDir);
            var files = new DirectoryInfo(logsDir)
                .GetFiles("*.log")
                .Where(f => !string.Equals(f.Name, "processed-signals.log", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(3)
                .ToList();

            if (files.Count == 0)
            {
                _logsBox.Text = "Nenhum log geral encontrado ainda.";
            }
            else
            {
                var builder = new StringBuilder();
                foreach (var file in files)
                {
                    builder.AppendLine($"===== {file.Name} =====");
                    foreach (var line in Tail(file.FullName, 120))
                    {
                        builder.AppendLine(line);
                    }

                    builder.AppendLine();
                }

                _logsBox.Text = builder.ToString();
            }

            var signalLogPath = Path.Combine(logsDir, "processed-signals.log");
            _signalLogBox.Text = File.Exists(signalLogPath)
                ? string.Join(Environment.NewLine, Tail(signalLogPath, 200))
                : "O log consolidado ainda não foi criado. Ele aparece quando algo sai da fila e tenta escrever no SQL.";
        }
        catch (IOException ioEx)
        {
            _logsBox.Text = "Falha temporária ao ler os logs: " + ioEx.Message;
        }
        catch (UnauthorizedAccessException authEx)
        {
            _logsBox.Text = "Acesso negado ao ler os logs: " + authEx.Message;
        }
    }

    private void AddEvent()
    {
        using var form = new EventEditorForm(_currentConfig, _dataRoot);
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            _currentConfig.AgentL.Events.Add(form.EventConfig);
            RefreshConfigEditorFromCurrent();
            BindEvents();
            RefreshDashboard();
            _statusLabel.Text = $"Evento '{form.EventConfig.EventId}' adicionado.";
        }
    }

    private void EditSelectedEvent()
    {
        var selected = GetSelectedEvent();
        if (selected is null)
        {
            return;
        }

        using var form = new EventEditorForm(_currentConfig, _dataRoot, selected);
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            var index = _currentConfig.AgentL.Events.FindIndex(x => x.EventId == selected.EventId);
            if (index >= 0)
            {
                _currentConfig.AgentL.Events[index] = form.EventConfig;
                RefreshConfigEditorFromCurrent();
                BindEvents();
                RefreshDashboard();
                _statusLabel.Text = $"Evento '{form.EventConfig.EventId}' atualizado.";
            }
        }
    }

    private void DuplicateSelectedEvent()
    {
        var selected = GetSelectedEvent();
        if (selected is null)
        {
            return;
        }

        var clone = new ComplexEventConfig
        {
            EventId = selected.EventId + "_Copia",
            Description = selected.Description,
            IsActive = selected.IsActive,
            TargetTable = selected.TargetTable,
            Trigger = selected.Trigger,
            DataTags = selected.DataTags.ToList(),
            ColumnMapping = selected.ColumnMapping.ToList()
        };

        _currentConfig.AgentL.Events.Add(clone);
        RefreshConfigEditorFromCurrent();
        BindEvents();
        RefreshDashboard();
        _statusLabel.Text = $"Evento '{clone.EventId}' duplicado.";
    }

    private void DeleteSelectedEvent()
    {
        var selected = GetSelectedEvent();
        if (selected is null)
        {
            return;
        }

        var confirm = MessageBox.Show(this, $"Excluir o evento '{selected.EventId}'?", "Confirmação", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _currentConfig.AgentL.Events.RemoveAll(x => x.EventId == selected.EventId);
        RefreshConfigEditorFromCurrent();
        BindEvents();
        RefreshDashboard();
        _statusLabel.Text = $"Evento '{selected.EventId}' removido.";
    }

    private ComplexEventConfig? GetSelectedEvent()
    {
        if (_eventsGrid.CurrentRow?.DataBoundItem is not EventGridRow row)
        {
            MessageBox.Show(this, "Selecione um evento primeiro.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }

        return _currentConfig.AgentL.Events.FirstOrDefault(x => x.EventId == row.EventId);
    }

    private void ImportLegacyConfig()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "JSON (*.json)|*.json|Todos os arquivos (*.*)|*.*",
            Title = "Selecione o config.json antigo"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var legacyJson = File.ReadAllText(dialog.FileName);
            _currentConfig = LegacyConfigConverter.FromLegacyJson(legacyJson);
            LoadVisualConfigFromCurrent();
            RefreshConfigEditorFromCurrent();
            BindEvents();
            RefreshDashboard();
            _statusLabel.Text = "Configuração antiga importada e convertida.";
            SelectTab("Configuração");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Falha na importação", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportConfigJson()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "JSON (*.json)|*.json",
            FileName = "AgentL.config.json"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        File.WriteAllText(dialog.FileName, _configEditor.Text);
        _statusLabel.Text = $"JSON exportado para {dialog.FileName}.";
    }

    private async Task StartWorkerAsync()
    {
        try
        {
            SaveCurrentConfig();
            var message = await _processController.StartAsync(_workerExePath);
            RefreshDashboard();
            RefreshLogs();
            _statusLabel.Text = message;

            if (!_processController.IsRunning())
            {
                SelectTab("Logs");
                MessageBox.Show(this, message + Environment.NewLine + Environment.NewLine + "Abra a aba de logs para ver o motivo da falha.", "Worker não iniciado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = "Falha ao iniciar o worker: " + ex.Message;
            MessageBox.Show(this, ex.Message, "Falha ao iniciar worker", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task StopWorkerAsync()
    {
        try
        {
            var message = await _processController.StopAsync();
            RefreshDashboard();
            RefreshLogs();
            _statusLabel.Text = message;
        }
        catch (Exception ex)
        {
            RefreshDashboard();
            RefreshLogs();
            _statusLabel.Text = "Falha ao parar o worker: " + ex.Message;
            MessageBox.Show(this, ex.Message, "Falha ao parar worker", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SelectTab(string title)
    {
        var page = _tabs.TabPages.Cast<TabPage>().FirstOrDefault(x => string.Equals(x.Text, title, StringComparison.OrdinalIgnoreCase));
        if (page is not null)
        {
            _tabs.SelectedTab = page;
        }
    }

    private string ResolveWorkerPath()
    {
        var candidate1 = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "worker", "AgentL.Worker.exe"));
        if (File.Exists(candidate1))
        {
            return candidate1;
        }

        var candidate2 = Path.Combine(AppContext.BaseDirectory, "AgentL.Worker.exe");
        if (File.Exists(candidate2))
        {
            return candidate2;
        }

        return candidate1;
    }

    private string ResolveTemplatePath()
    {
        var candidate1 = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "worker", "appsettings.template.json"));
        if (File.Exists(candidate1))
        {
            return candidate1;
        }

        var candidate2 = Path.Combine(AppContext.BaseDirectory, "appsettings.template.json");
        if (File.Exists(candidate2))
        {
            return candidate2;
        }

        return candidate1;
    }

    private static IEnumerable<string> Tail(string filePath, int maxLines)
    {
        var queue = new Queue<string>();
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        while (!reader.EndOfStream)
        {
            var line = reader.ReadLine() ?? string.Empty;
            queue.Enqueue(line);
            while (queue.Count > maxLines)
            {
                queue.Dequeue();
            }
        }

        return queue;
    }

    private static decimal ClampToNumeric(int value, NumericUpDown control)
    {
        return Math.Clamp(value, (int)control.Minimum, (int)control.Maximum);
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }

    private static string? NullIfWhiteSpace(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed class EventGridRow
    {
        public string EventId { get; init; } = string.Empty;
        public bool Ativo { get; init; }
        public string Tipo { get; init; } = string.Empty;
        public string Tabela { get; init; } = string.Empty;
        public int Tags { get; init; }
        public int Mapeamentos { get; init; }
        public string Descricao { get; init; } = string.Empty;
    }
}
