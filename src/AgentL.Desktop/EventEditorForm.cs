using AgentL.Core.Configuration;
using AgentL.Core.Services;

namespace AgentL.Desktop;

internal sealed class EventEditorForm : Form
{
    private readonly RootConfig _runtimeConfig;
    private readonly string _dataRoot;
    private readonly TagAddressResolver _tagAddressResolver;
    private readonly OpcTagTestService _tagTestService;
    private readonly TextBox _eventId = new();
    private readonly TextBox _description = new();
    private readonly CheckBox _isActive = new() { Text = "Evento ativo", Checked = true, AutoSize = true };
    private readonly TextBox _targetTable = new();

    private readonly ComboBox _triggerType = new();
    private readonly ComboBox _triggerTagSelector = new();
    private readonly Label _triggerTagInfo = new() { AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 6, 0, 0) };
    private readonly ComboBox _triggerCondition = new();
    private readonly TextBox _triggerValue = new();
    private readonly NumericUpDown _pollingInterval = new() { Minimum = 100, Maximum = 600000, Increment = 100, Value = 1000 };
    private readonly NumericUpDown _delayMs = new() { Minimum = 0, Maximum = 600000, Increment = 100, Value = 0 };
    private readonly ComboBox _logicOperator = new();
    private readonly ComboBox _timeType = new();
    private readonly ComboBox _timeSource = new();
    private readonly MaskedTextBox _triggerTime = new() { Mask = "00:00:00", Text = "070000" };
    private readonly NumericUpDown _triggerDay = new() { Minimum = 1, Maximum = 31, Value = 1 };
    private readonly NumericUpDown _shiftId = new() { Minimum = 1, Maximum = 12, Value = 1 };
    private readonly CheckedListBox _weekDays = new() { CheckOnClick = true, Height = 110 };
    private readonly ComboBox _plcYearTag = new();
    private readonly ComboBox _plcMonthTag = new();
    private readonly ComboBox _plcDayTag = new();
    private readonly ComboBox _plcHourTag = new();
    private readonly ComboBox _plcMinuteTag = new();
    private readonly ComboBox _plcSecondTag = new();
    private readonly CheckBox _plcValuesAreBcd = new() { Text = "Valores do relógio PLC em BCD", Checked = true, AutoSize = true };
    private readonly Label _helpLabel = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
    private readonly Label _lblTriggerType = new() { Text = "Tipo de gatilho", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblTriggerCondition = new() { Text = "Condição", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblTriggerTag = new() { Text = "Tag principal", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblTriggerValue = new() { Text = "Valor de comparação", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblPolling = new() { Text = "Leitura a cada (ms)", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblDelay = new() { Text = "Atraso adicional (ms)", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblLogicOperator = new() { Text = "Lógica entre condições", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblTimeType = new() { Text = "Modo do gatilho de tempo", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblTriggerTime = new() { Text = "Horário", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblTriggerDay = new() { Text = "Dia do mês", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblShiftId = new() { Text = "Turno", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblWeekDays = new() { Text = "Dias da semana", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblTimeSource = new() { Text = "Fonte de tempo", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly GroupBox _plcClockBox = new();
    private readonly GroupBox _conditionsBox = new();

    private readonly DataGridView _dataTagsGrid = new();
    private readonly DataGridView _conditionsGrid = new();
    private readonly DataGridView _mappingsGrid = new();
    private readonly ComboBox _operationType = new();
    private readonly CheckBox _limitToSingleRow = new() { Text = "Atualizar só uma linha", Checked = true, AutoSize = true };
    private readonly CheckBox _insertIfNotFound = new() { Text = "Inserir se não encontrar registro", AutoSize = true };
    private readonly TextBox _orderBy = new() { Text = "ID DESC" };
    private readonly DataGridView _matchCriteriaGrid = new();
    private readonly Label _operationHint = new() { AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 6, 0, 0) };
    private readonly TextBox _tagTestInput = new();
    private readonly TextBox _tagTestResolved = new();
    private readonly TextBox _tagTestValue = new();
    private readonly TextBox _tagTestError = new();

    public ComplexEventConfig EventConfig { get; private set; } = new();

    public EventEditorForm(RootConfig? runtimeConfig = null, string? dataRoot = null, ComplexEventConfig? eventConfig = null)
    {
        _runtimeConfig = runtimeConfig ?? new RootConfig();
        _dataRoot = string.IsNullOrWhiteSpace(dataRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AgentL")
            : dataRoot;
        _tagAddressResolver = new TagAddressResolver(new OpcTagParser());
        _tagTestService = new OpcTagTestService(_tagAddressResolver);
        Text = eventConfig is null ? "Novo evento" : $"Editar evento - {eventConfig.EventId}";
        Width = 1500;
        Height = 980;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1380, 900);
        WindowState = FormWindowState.Maximized;
        AutoScaleMode = AutoScaleMode.Dpi;

        _triggerType.DropDownStyle = ComboBoxStyle.DropDownList;
        _triggerTagSelector.DropDownStyle = ComboBoxStyle.DropDownList;
        _triggerCondition.DropDownStyle = ComboBoxStyle.DropDownList;
        _logicOperator.DropDownStyle = ComboBoxStyle.DropDownList;
        _timeType.DropDownStyle = ComboBoxStyle.DropDownList;
        _timeSource.DropDownStyle = ComboBoxStyle.DropDownList;
        _operationType.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var combo in new[] { _plcYearTag, _plcMonthTag, _plcDayTag, _plcHourTag, _plcMinuteTag, _plcSecondTag })
        {
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
        }

        _triggerType.Items.AddRange(new object[] { "tag_change", "multiple_tags", "cyclic", "time_based" });
        _triggerCondition.Items.AddRange(new object[] { "equals", "not_equals", "greater_than", "less_than", "greater_equal", "less_equal", "changes" });
        _logicOperator.Items.AddRange(new object[] { "AND", "OR" });
        _timeType.Items.AddRange(new object[] { "daily", "weekly", "monthly", "shift_end", "shift_end_all", "shift_start", "shift_start_all" });
        _timeSource.Items.AddRange(new object[] { "system_time", "plc_time" });
        _operationType.Items.AddRange(new object[] { "insert", "update", "close_open", "upsert" });

        _triggerType.SelectedIndexChanged += (_, _) => RefreshTriggerPanels();
        _timeType.SelectedIndexChanged += (_, _) => RefreshTriggerPanels();
        _timeSource.SelectedIndexChanged += (_, _) => RefreshTriggerPanels();
        _operationType.SelectedIndexChanged += (_, _) => RefreshPersistencePanels();
        _triggerTagSelector.SelectedIndexChanged += (_, _) => RefreshTriggerTagInfo();
        _dataTagsGrid.RowsAdded += (_, _) => RefreshAliasOptions();
        _dataTagsGrid.RowsRemoved += (_, _) => RefreshAliasOptions();
        _dataTagsGrid.CellValueChanged += (_, _) => RefreshAliasOptions();
        _dataTagsGrid.SelectionChanged += (_, _) => LoadSelectedTagPreview();
        _dataTagsGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_dataTagsGrid.IsCurrentCellDirty)
            {
                _dataTagsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _mappingsGrid.DataError += (_, _) => { };
        _conditionsGrid.DataError += (_, _) => { };

        ConfigureWeekdays();
        ConfigureTagsGrid();
        ConfigureConditionsGrid();
        ConfigureMappingsGrid();
        ConfigureMatchCriteriaGrid();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(12)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(BuildHeader(), 0, 0);
        root.Controls.Add(BuildTabs(), 0, 1);
        root.Controls.Add(BuildFooter(), 0, 2);

        Controls.Add(root);

        LoadFrom(eventConfig ?? BuildDefault());
    }

    private Control BuildHeader()
    {
        var card = new GroupBox
        {
            Text = "Identificação do evento",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 4,
            AutoSize = true
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (var i = 0; i < 4; i++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        layout.Controls.Add(new Label { Text = "Código do evento", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        layout.Controls.Add(_eventId, 1, 0);
        layout.Controls.Add(new Label { Text = "Tabela SQL", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        layout.Controls.Add(_targetTable, 3, 0);

        layout.Controls.Add(new Label { Text = "Descrição", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        layout.Controls.Add(_description, 1, 1);
        layout.SetColumnSpan(_description, 3);

        layout.Controls.Add(_isActive, 0, 2);
        layout.SetColumnSpan(_isActive, 2);

        var hint = new Label
        {
            Text = "Dica: primeiro cadastre as tags do evento, depois escolha como o gatilho dispara e por fim mapeie as colunas do banco.",
            AutoSize = true,
            ForeColor = Color.DimGray,
            Padding = new Padding(0, 8, 0, 0)
        };
        layout.Controls.Add(hint, 0, 3);
        layout.SetColumnSpan(hint, 4);

        _eventId.Dock = DockStyle.Fill;
        _targetTable.Dock = DockStyle.Fill;
        _description.Dock = DockStyle.Fill;

        card.Controls.Add(layout);
        return card;
    }

    private Control BuildTabs()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildTagsTab());
        tabs.TabPages.Add(BuildTriggerTab());
        tabs.TabPages.Add(BuildMappingsTab());
        tabs.TabPages.Add(BuildPersistenceTab());
        return tabs;
    }

    private TabPage BuildTagsTab()
    {
        var page = new TabPage("Tags do evento");

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var tagsBox = new GroupBox
        {
            Text = "Cadastro visual das tags",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };

        var tagsLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        tagsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tagsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tagsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tagsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 320));

        tagsLayout.Controls.Add(new Label
        {
            Text = "Cadastre aqui o mapeamento das tags. Você pode usar NodeId OPC UA direto, Browse Path ou legado Siemens com Access Name.",
            AutoSize = true,
            Padding = new Padding(0, 0, 0, 8)
        }, 0, 0);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight
        };
        toolbar.Controls.Add(MakeMiniButton("Adicionar tag", (_, _) => _dataTagsGrid.Rows.Add("", "legacy_siemens", "", "", "", "")));
        toolbar.Controls.Add(MakeMiniButton("Remover tag", (_, _) => RemoveCurrentRow(_dataTagsGrid)));
        toolbar.Controls.Add(MakeMiniButton("Testar tag", async (_, _) => await TestSelectedTagAsync()));

        tagsLayout.Controls.Add(toolbar, 0, 1);
        _dataTagsGrid.MinimumSize = new Size(1100, 300);
        tagsLayout.Controls.Add(_dataTagsGrid, 0, 2);
        tagsBox.Controls.Add(tagsLayout);

        var testBox = new GroupBox
        {
            Text = "Teste de leitura da tag",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var resultLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 5,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        resultLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        resultLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 5; i++) resultLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        ConfigureReadOnlyBox(_tagTestInput);
        ConfigureReadOnlyBox(_tagTestResolved);
        ConfigureReadOnlyBox(_tagTestValue);
        ConfigureReadOnlyBox(_tagTestError, 90);

        resultLayout.Controls.Add(new Label { Text = "Endereço digitado", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        resultLayout.Controls.Add(_tagTestInput, 1, 0);
        resultLayout.Controls.Add(new Label { Text = "Forma resolvida", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        resultLayout.Controls.Add(_tagTestResolved, 1, 1);
        resultLayout.Controls.Add(new Label { Text = "Valor lido", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        resultLayout.Controls.Add(_tagTestValue, 1, 2);
        resultLayout.Controls.Add(new Label { Text = "Erro de resolução", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 3);
        resultLayout.Controls.Add(_tagTestError, 1, 3);

        var hint = new Label
        {
            Text = "Selecione uma tag acima e clique em Testar tag. O teste usa a conexão OPC configurada na tela principal.",
            AutoSize = true,
            ForeColor = Color.DimGray,
            Padding = new Padding(0, 8, 0, 0)
        };
        resultLayout.Controls.Add(hint, 0, 4);
        resultLayout.SetColumnSpan(hint, 2);
        testBox.Controls.Add(resultLayout);

        root.Controls.Add(tagsBox, 0, 0);
        root.Controls.Add(testBox, 0, 1);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(root);
        page.Controls.Add(scroller);
        return page;
    }

    private TabPage BuildTriggerTab()
    {
        var page = new TabPage("Gatilho");

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(8),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var top = new GroupBox
        {
            Text = "Como esse evento dispara",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 11,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        layout.Controls.Add(_lblTriggerType, 0, 0);
        layout.Controls.Add(_triggerType, 1, 0);
        layout.Controls.Add(_lblTriggerCondition, 2, 0);
        layout.Controls.Add(_triggerCondition, 3, 0);

        layout.Controls.Add(_lblTriggerTag, 0, 1);
        layout.Controls.Add(_triggerTagSelector, 1, 1);
        layout.Controls.Add(_lblTriggerValue, 2, 1);
        layout.Controls.Add(_triggerValue, 3, 1);

        layout.Controls.Add(_triggerTagInfo, 0, 2);
        layout.SetColumnSpan(_triggerTagInfo, 4);

        layout.Controls.Add(_lblPolling, 0, 3);
        layout.Controls.Add(_pollingInterval, 1, 3);
        layout.Controls.Add(_lblDelay, 2, 3);
        layout.Controls.Add(_delayMs, 3, 3);

        layout.Controls.Add(_lblLogicOperator, 0, 4);
        layout.Controls.Add(_logicOperator, 1, 4);
        layout.Controls.Add(_lblTimeType, 2, 4);
        layout.Controls.Add(_timeType, 3, 4);

        layout.Controls.Add(_lblTriggerTime, 0, 5);
        layout.Controls.Add(_triggerTime, 1, 5);
        layout.Controls.Add(_lblTriggerDay, 2, 5);
        layout.Controls.Add(_triggerDay, 3, 5);

        layout.Controls.Add(_lblShiftId, 0, 6);
        layout.Controls.Add(_shiftId, 1, 6);
        layout.Controls.Add(_lblWeekDays, 2, 6);
        layout.Controls.Add(_weekDays, 3, 6);

        layout.Controls.Add(_lblTimeSource, 0, 7);
        layout.Controls.Add(_timeSource, 1, 7);

        var plcClockLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 4,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        plcClockLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        plcClockLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        plcClockLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        plcClockLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        plcClockLayout.Controls.Add(new Label { Text = "Ano PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        plcClockLayout.Controls.Add(_plcYearTag, 1, 0);
        plcClockLayout.Controls.Add(new Label { Text = "Mês PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        plcClockLayout.Controls.Add(_plcMonthTag, 3, 0);
        plcClockLayout.Controls.Add(new Label { Text = "Dia PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        plcClockLayout.Controls.Add(_plcDayTag, 1, 1);
        plcClockLayout.Controls.Add(new Label { Text = "Hora PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 1);
        plcClockLayout.Controls.Add(_plcHourTag, 3, 1);
        plcClockLayout.Controls.Add(new Label { Text = "Minuto PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        plcClockLayout.Controls.Add(_plcMinuteTag, 1, 2);
        plcClockLayout.Controls.Add(new Label { Text = "Segundo PLC", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 2);
        plcClockLayout.Controls.Add(_plcSecondTag, 3, 2);
        plcClockLayout.Controls.Add(_plcValuesAreBcd, 0, 3);
        plcClockLayout.SetColumnSpan(_plcValuesAreBcd, 4);

        _plcClockBox.Text = "Relógio do PLC global (definido na configuração do sistema)";
        _plcClockBox.Dock = DockStyle.Top;
        _plcClockBox.Padding = new Padding(8);
        _plcClockBox.AutoSize = true;
        _plcClockBox.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _plcClockBox.Controls.Clear();
        _plcClockBox.Controls.Add(plcClockLayout);
        layout.Controls.Add(_plcClockBox, 0, 8);
        layout.SetColumnSpan(_plcClockBox, 4);

        layout.Controls.Add(_helpLabel, 0, 9);
        layout.SetColumnSpan(_helpLabel, 4);

        _triggerType.Dock = DockStyle.Fill;
        _triggerTagSelector.Dock = DockStyle.Fill;
        _triggerCondition.Dock = DockStyle.Fill;
        _triggerValue.Dock = DockStyle.Fill;
        _logicOperator.Dock = DockStyle.Fill;
        _timeType.Dock = DockStyle.Fill;
        _timeSource.Dock = DockStyle.Fill;
        foreach (var combo in new[] { _plcYearTag, _plcMonthTag, _plcDayTag, _plcHourTag, _plcMinuteTag, _plcSecondTag })
        {
            combo.Dock = DockStyle.Fill;
        }
        _triggerTime.Width = 90;

        top.Controls.Add(layout);

        _conditionsBox.Text = "Condições adicionais para múltiplas tags";
        _conditionsBox.Dock = DockStyle.Top;
        _conditionsBox.Padding = new Padding(12);
        _conditionsBox.AutoSize = true;
        _conditionsBox.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _conditionsBox.Controls.Clear();
        var bottomLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        bottomLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bottomLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bottomLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 260));

        bottomLayout.Controls.Add(new Label
        {
            Text = "Use esta grade quando o disparo depender da combinação de mais de uma tag. Escolha a tag cadastrada, a condição e o valor.",
            AutoSize = true,
            Padding = new Padding(0, 0, 0, 8)
        }, 0, 0);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        toolbar.Controls.Add(MakeMiniButton("Adicionar condição", (_, _) => _conditionsGrid.Rows.Add("", "equals", "")));
        toolbar.Controls.Add(MakeMiniButton("Remover condição", (_, _) => RemoveCurrentRow(_conditionsGrid)));

        bottomLayout.Controls.Add(toolbar, 0, 1);
        _conditionsGrid.MinimumSize = new Size(1100, 240);
        bottomLayout.Controls.Add(_conditionsGrid, 0, 2);
        _conditionsBox.Controls.Add(bottomLayout);

        root.Controls.Add(top, 0, 0);
        root.Controls.Add(_conditionsBox, 0, 1);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(root);
        page.Controls.Add(scroller);
        return page;
    }

    private TabPage BuildMappingsTab()
    {
        var page = new TabPage("Mapeamento SQL");
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(8),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        layout.Controls.Add(new Label
        {
            Text = "Defina como cada coluna da tabela SQL será preenchida. Você pode usar valor de tag, horário do evento, horário do sistema, horário do PLC, valor fixo ou fórmula.",
            AutoSize = true,
            Padding = new Padding(0, 0, 0, 8)
        }, 0, 0);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        toolbar.Controls.Add(MakeMiniButton("Adicionar coluna", (_, _) => _mappingsGrid.Rows.Add("", "tag_value", "", "", "")));
        toolbar.Controls.Add(MakeMiniButton("Remover coluna", (_, _) => RemoveCurrentRow(_mappingsGrid)));

        layout.Controls.Add(toolbar, 0, 1);
        layout.Controls.Add(_mappingsGrid, 0, 2);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(layout);
        page.Controls.Add(scroller);
        return page;
    }

    private TabPage BuildPersistenceTab()
    {
        var page = new TabPage("Operações SQL");

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var operationBox = new GroupBox
        {
            Text = "Como este evento grava no SQL",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };

        var operationLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 4,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        operationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        operationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        operationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        operationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        operationLayout.Controls.Add(new Label { Text = "Tipo de operação", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        operationLayout.Controls.Add(_operationType, 1, 0);
        operationLayout.Controls.Add(new Label { Text = "Order by da busca", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        operationLayout.Controls.Add(_orderBy, 3, 0);

        operationLayout.Controls.Add(_limitToSingleRow, 0, 1);
        operationLayout.Controls.Add(_insertIfNotFound, 1, 1);
        operationLayout.SetColumnSpan(_insertIfNotFound, 3);

        operationLayout.Controls.Add(_operationHint, 0, 2);
        operationLayout.SetColumnSpan(_operationHint, 4);

        var hint = new Label
        {
            Text = "Exemplo: Início = insert, Fim = close_open. Para atualizar linha existente, crie critérios de busca logo abaixo.",
            AutoSize = true,
            ForeColor = Color.DimGray,
            Padding = new Padding(0, 8, 0, 0)
        };
        operationLayout.Controls.Add(hint, 0, 3);
        operationLayout.SetColumnSpan(hint, 4);

        _operationType.Dock = DockStyle.Fill;
        _orderBy.Dock = DockStyle.Fill;
        operationBox.Controls.Add(operationLayout);

        var criteriaBox = new GroupBox
        {
            Text = "Como localizar a linha para atualizar",
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };

        var criteriaLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        criteriaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        criteriaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        criteriaLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 260));

        criteriaLayout.Controls.Add(new Label
        {
            Text = "Cada linha abaixo vira uma condição WHERE. Ex.: Maquina = tag 'Linha' e Status = valor fixo 'ABERTO'.",
            AutoSize = true,
            Padding = new Padding(0, 0, 0, 8)
        }, 0, 0);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        toolbar.Controls.Add(MakeMiniButton("Adicionar critério", (_, _) => _matchCriteriaGrid.Rows.Add("", "static", "", "")));
        toolbar.Controls.Add(MakeMiniButton("Remover critério", (_, _) => RemoveCurrentRow(_matchCriteriaGrid)));
        criteriaLayout.Controls.Add(toolbar, 0, 1);

        _matchCriteriaGrid.MinimumSize = new Size(1100, 240);
        criteriaLayout.Controls.Add(_matchCriteriaGrid, 0, 2);
        criteriaBox.Controls.Add(criteriaLayout);

        root.Controls.Add(operationBox, 0, 0);
        root.Controls.Add(criteriaBox, 0, 1);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(root);
        page.Controls.Add(scroller);
        return page;
    }

    private Control BuildFooter()
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        var save = new Button { Text = "Salvar evento", AutoSize = true };
        save.Click += (_, _) => SaveAndClose();
        panel.Controls.Add(cancel);
        panel.Controls.Add(save);
        AcceptButton = save;
        CancelButton = cancel;
        return panel;
    }

    private Button MakeMiniButton(string text, EventHandler onClick)
    {
        var button = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 8, 8) };
        button.Click += onClick;
        return button;
    }

    private void ConfigureWeekdays()
    {
        _weekDays.Items.Add(new DiaSemanaItem(1, "Segunda-feira"));
        _weekDays.Items.Add(new DiaSemanaItem(2, "Terça-feira"));
        _weekDays.Items.Add(new DiaSemanaItem(3, "Quarta-feira"));
        _weekDays.Items.Add(new DiaSemanaItem(4, "Quinta-feira"));
        _weekDays.Items.Add(new DiaSemanaItem(5, "Sexta-feira"));
        _weekDays.Items.Add(new DiaSemanaItem(6, "Sábado"));
        _weekDays.Items.Add(new DiaSemanaItem(7, "Domingo"));
    }

    private void ConfigureTagsGrid()
    {
        _dataTagsGrid.Dock = DockStyle.Fill;
        _dataTagsGrid.AllowUserToAddRows = false;
        _dataTagsGrid.AllowUserToDeleteRows = false;
        _dataTagsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _dataTagsGrid.RowHeadersVisible = false;
        _dataTagsGrid.BackgroundColor = Color.White;
        _dataTagsGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _dataTagsGrid.MultiSelect = false;

        _dataTagsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Alias", HeaderText = "Apelido" });
        _dataTagsGrid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "AddressMode",
            HeaderText = "Tipo",
            DataSource = new[] { "legacy_siemens", "browse_path", "node_id" }
        });
        _dataTagsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "AccessName", HeaderText = "Access Name / CPU" });
        _dataTagsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LegacyAddress", HeaderText = "Endereço legado" });
        _dataTagsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "OpcBrowsePath", HeaderText = "Browse Path OPC UA" });
        _dataTagsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "OpcNodeId", HeaderText = "NodeId OPC UA" });
    }

    private void ConfigureConditionsGrid()
    {
        _conditionsGrid.Dock = DockStyle.Fill;
        _conditionsGrid.AllowUserToAddRows = false;
        _conditionsGrid.AllowUserToDeleteRows = false;
        _conditionsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _conditionsGrid.RowHeadersVisible = false;
        _conditionsGrid.BackgroundColor = Color.White;
        _conditionsGrid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "TagAlias",
            HeaderText = "Tag cadastrada",
            DataSource = new List<string> { string.Empty }
        });
        _conditionsGrid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "Condition",
            HeaderText = "Condição",
            DataSource = new[] { "equals", "not_equals", "greater_than", "less_than", "greater_equal", "less_equal", "changes" }
        });
        _conditionsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "TriggerValue", HeaderText = "Valor" });
    }

    private void ConfigureMappingsGrid()
    {
        _mappingsGrid.Dock = DockStyle.Fill;
        _mappingsGrid.AllowUserToAddRows = false;
        _mappingsGrid.AllowUserToDeleteRows = false;
        _mappingsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _mappingsGrid.RowHeadersVisible = false;
        _mappingsGrid.BackgroundColor = Color.White;

        _mappingsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "TargetColumn", HeaderText = "Coluna no banco" });
        _mappingsGrid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "SourceType",
            HeaderText = "Origem",
            DataSource = new[] { "tag_value", "event_timestamp", "system_timestamp", "plc_timestamp", "static_value", "formula" }
        });
        _mappingsGrid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "SourceAlias",
            HeaderText = "Qual tag usar",
            DataSource = new List<string> { string.Empty }
        });
        _mappingsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "StaticValue", HeaderText = "Valor fixo" });
        _mappingsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Formula", HeaderText = "Fórmula" });
    }

    private void ConfigureMatchCriteriaGrid()
    {
        _matchCriteriaGrid.Dock = DockStyle.Fill;
        _matchCriteriaGrid.AllowUserToAddRows = false;
        _matchCriteriaGrid.AllowUserToDeleteRows = false;
        _matchCriteriaGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _matchCriteriaGrid.RowHeadersVisible = false;
        _matchCriteriaGrid.BackgroundColor = Color.White;

        _matchCriteriaGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "TargetColumn", HeaderText = "Coluna para localizar" });
        _matchCriteriaGrid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "SourceType",
            HeaderText = "Origem",
            DataSource = new[] { "static", "tag_value" }
        });
        _matchCriteriaGrid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "SourceAlias",
            HeaderText = "Qual tag usar",
            DataSource = new List<string> { string.Empty }
        });
        _matchCriteriaGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "StaticValue", HeaderText = "Valor fixo" });
    }

    private void LoadFrom(ComplexEventConfig eventConfig)
    {
        _eventId.Text = eventConfig.EventId;
        _description.Text = eventConfig.Description;
        _isActive.Checked = eventConfig.IsActive;
        _targetTable.Text = eventConfig.TargetTable;
        _triggerType.SelectedItem = eventConfig.Trigger.Type;
        _triggerCondition.SelectedItem = eventConfig.Trigger.TriggerCondition;
        _triggerValue.Text = eventConfig.Trigger.TriggerValue ?? string.Empty;
        _pollingInterval.Value = Math.Clamp(eventConfig.Trigger.PollingIntervalMs, (int)_pollingInterval.Minimum, (int)_pollingInterval.Maximum);
        _delayMs.Value = Math.Clamp(eventConfig.Trigger.DelayMs, (int)_delayMs.Minimum, (int)_delayMs.Maximum);
        _logicOperator.SelectedItem = eventConfig.Trigger.LogicOperator;
        _timeType.SelectedItem = eventConfig.Trigger.TimeType;
        _timeSource.SelectedItem = eventConfig.Trigger.TimeSource;
        _triggerTime.Text = NormalizeTime(eventConfig.Trigger.TriggerTime ?? "07:00:00");
        _triggerDay.Value = Math.Clamp(eventConfig.Trigger.TriggerDay ?? 1, (int)_triggerDay.Minimum, (int)_triggerDay.Maximum);
        _shiftId.Value = Math.Clamp(eventConfig.Trigger.ShiftId ?? 1, (int)_shiftId.Minimum, (int)_shiftId.Maximum);
        _plcValuesAreBcd.Checked = eventConfig.Trigger.PlcClock.ValuesAreBcd;

        if (_triggerType.SelectedIndex < 0) _triggerType.SelectedIndex = 0;
        if (_triggerCondition.SelectedIndex < 0) _triggerCondition.SelectedIndex = 0;
        if (_logicOperator.SelectedIndex < 0) _logicOperator.SelectedIndex = 0;
        if (_timeType.SelectedIndex < 0) _timeType.SelectedIndex = 0;
        if (_timeSource.SelectedIndex < 0) _timeSource.SelectedIndex = 0;
        _operationType.SelectedItem = eventConfig.Persistence.OperationType;
        if (_operationType.SelectedIndex < 0) _operationType.SelectedIndex = 0;
        _limitToSingleRow.Checked = eventConfig.Persistence.LimitToSingleRow;
        _insertIfNotFound.Checked = eventConfig.Persistence.InsertIfNotFound;
        _orderBy.Text = string.IsNullOrWhiteSpace(eventConfig.Persistence.OrderBy) ? "ID DESC" : eventConfig.Persistence.OrderBy;

        _dataTagsGrid.Rows.Clear();
        foreach (var tag in eventConfig.DataTags)
        {
            var mode = string.IsNullOrWhiteSpace(tag.AddressMode) ? GuessModeFromTag(tag.TagId) : tag.AddressMode;
            var legacyText = !string.IsNullOrWhiteSpace(tag.LegacyAddress)
                ? tag.LegacyAddress
                : ExtractLegacyAddress(tag.TagId);
            var accessName = !string.IsNullOrWhiteSpace(tag.AccessName)
                ? tag.AccessName
                : ExtractAccessName(tag.TagId);
            var browsePath = !string.IsNullOrWhiteSpace(tag.OpcBrowsePath)
                ? tag.OpcBrowsePath
                : (string.Equals(mode, "browse_path", StringComparison.OrdinalIgnoreCase) ? tag.TagId : string.Empty);
            var nodeId = !string.IsNullOrWhiteSpace(tag.OpcNodeId)
                ? tag.OpcNodeId
                : (string.Equals(mode, "node_id", StringComparison.OrdinalIgnoreCase) ? tag.TagId : string.Empty);
            _dataTagsGrid.Rows.Add(tag.Alias, mode, accessName, legacyText, browsePath, nodeId);
        }

        RefreshAliasOptions();
        SetComboAlias(_plcYearTag, ResolveAliasForTagId(_runtimeConfig.AgentL.PlcClock.YearTag) ?? _runtimeConfig.AgentL.PlcClock.YearTag);
        SetComboAlias(_plcMonthTag, ResolveAliasForTagId(_runtimeConfig.AgentL.PlcClock.MonthTag) ?? _runtimeConfig.AgentL.PlcClock.MonthTag);
        SetComboAlias(_plcDayTag, ResolveAliasForTagId(_runtimeConfig.AgentL.PlcClock.DayTag) ?? _runtimeConfig.AgentL.PlcClock.DayTag);
        SetComboAlias(_plcHourTag, ResolveAliasForTagId(_runtimeConfig.AgentL.PlcClock.HourTag) ?? _runtimeConfig.AgentL.PlcClock.HourTag);
        SetComboAlias(_plcMinuteTag, ResolveAliasForTagId(_runtimeConfig.AgentL.PlcClock.MinuteTag) ?? _runtimeConfig.AgentL.PlcClock.MinuteTag);
        SetComboAlias(_plcSecondTag, ResolveAliasForTagId(_runtimeConfig.AgentL.PlcClock.SecondTag) ?? _runtimeConfig.AgentL.PlcClock.SecondTag);

        var selectedTriggerAlias = ResolveAliasForTagId(eventConfig.Trigger.TagId);
        if (selectedTriggerAlias is not null)
        {
            _triggerTagSelector.SelectedItem = selectedTriggerAlias;
        }
        else if (!string.IsNullOrWhiteSpace(eventConfig.Trigger.TagId))
        {
            EnsureComboContains(_triggerTagSelector, eventConfig.Trigger.TagId!);
            _triggerTagSelector.SelectedItem = eventConfig.Trigger.TagId;
        }

        _conditionsGrid.Rows.Clear();
        foreach (var condition in eventConfig.Trigger.TagConditions)
        {
            var aliasOrTag = ResolveAliasForTagId(condition.TagId) ?? condition.TagId;
            EnsureConditionsComboContains(aliasOrTag);
            _conditionsGrid.Rows.Add(aliasOrTag, condition.TriggerCondition, condition.TriggerValue ?? string.Empty);
        }

        _mappingsGrid.Rows.Clear();
        foreach (var mapping in eventConfig.ColumnMapping)
        {
            if (!string.IsNullOrWhiteSpace(mapping.SourceAlias))
            {
                EnsureMappingsComboContains(mapping.SourceAlias!);
            }
            _mappingsGrid.Rows.Add(mapping.TargetColumn, mapping.SourceType, mapping.SourceAlias ?? string.Empty, mapping.StaticValue ?? string.Empty, mapping.Formula ?? string.Empty);
        }

        _matchCriteriaGrid.Rows.Clear();
        foreach (var criterion in eventConfig.Persistence.MatchCriteria)
        {
            if (!string.IsNullOrWhiteSpace(criterion.SourceAlias))
            {
                EnsureMatchCriteriaComboContains(criterion.SourceAlias!);
            }
            _matchCriteriaGrid.Rows.Add(criterion.TargetColumn, criterion.SourceType, criterion.SourceAlias ?? string.Empty, criterion.StaticValue ?? string.Empty);
        }

        foreach (DiaSemanaItem item in _weekDays.Items)
        {
            var shouldCheck = eventConfig.Trigger.TriggerDays.Contains(item.Codigo);
            _weekDays.SetItemChecked(_weekDays.Items.IndexOf(item), shouldCheck);
        }

        RefreshTriggerPanels();
        RefreshTriggerTagInfo();
        RefreshPersistencePanels();
    }

    private void SetComboAlias(ComboBox combo, string? value)
    {
        var text = value ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            combo.SelectedItem = string.Empty;
            return;
        }

        EnsureComboContains(combo, text);
        combo.SelectedItem = text;
    }

    private void RefreshTriggerPanels()
    {
        var triggerType = _triggerType.SelectedItem?.ToString() ?? "tag_change";
        var isTagChange = string.Equals(triggerType, "tag_change", StringComparison.OrdinalIgnoreCase);
        var isMultiple = string.Equals(triggerType, "multiple_tags", StringComparison.OrdinalIgnoreCase);
        var isTime = string.Equals(triggerType, "time_based", StringComparison.OrdinalIgnoreCase);
        var isCyclic = string.Equals(triggerType, "cyclic", StringComparison.OrdinalIgnoreCase);

        var timeType = _timeType.SelectedItem?.ToString() ?? "daily";
        var isShiftSpecific = string.Equals(timeType, "shift_end", StringComparison.OrdinalIgnoreCase)
            || string.Equals(timeType, "shift_start", StringComparison.OrdinalIgnoreCase);
        var isShiftAll = string.Equals(timeType, "shift_end_all", StringComparison.OrdinalIgnoreCase)
            || string.Equals(timeType, "shift_start_all", StringComparison.OrdinalIgnoreCase);
        var isMonthly = string.Equals(timeType, "monthly", StringComparison.OrdinalIgnoreCase);
        var isWeekly = string.Equals(timeType, "weekly", StringComparison.OrdinalIgnoreCase);
        var showFixedSchedule = isTime && !isShiftSpecific && !isShiftAll;
        var usePlcClock = isTime && string.Equals(_timeSource.SelectedItem?.ToString(), "plc_time", StringComparison.OrdinalIgnoreCase);

        _lblTriggerTag.Visible = _triggerTagSelector.Visible = isTagChange;
        _lblTriggerCondition.Visible = _triggerCondition.Visible = isTagChange;
        _lblTriggerValue.Visible = _triggerValue.Visible = isTagChange;
        _triggerTagInfo.Visible = isTagChange;

        _lblPolling.Visible = _pollingInterval.Visible = !isTime;
        _lblDelay.Visible = _delayMs.Visible = !isTime;

        _lblLogicOperator.Visible = _logicOperator.Visible = isMultiple;
        _conditionsBox.Visible = isMultiple;
        _conditionsGrid.Enabled = isMultiple;

        _lblTimeType.Visible = _timeType.Visible = isTime;
        _lblTimeSource.Visible = _timeSource.Visible = isTime;

        _lblTriggerTime.Visible = _triggerTime.Visible = showFixedSchedule;
        _lblTriggerDay.Visible = _triggerDay.Visible = isTime && isMonthly;
        _lblWeekDays.Visible = _weekDays.Visible = isTime && isWeekly;
        _lblShiftId.Visible = _shiftId.Visible = isTime && isShiftSpecific;

        _plcClockBox.Visible = usePlcClock;
        foreach (var combo in new[] { _plcYearTag, _plcMonthTag, _plcDayTag, _plcHourTag, _plcMinuteTag, _plcSecondTag })
        {
            combo.Enabled = usePlcClock;
        }
        _plcValuesAreBcd.Enabled = usePlcClock;

        _triggerTagSelector.Enabled = isTagChange;
        _triggerCondition.Enabled = isTagChange;
        _triggerValue.Enabled = isTagChange;
        _logicOperator.Enabled = isMultiple;
        _timeType.Enabled = isTime;
        _timeSource.Enabled = isTime;
        _triggerTime.Enabled = showFixedSchedule;
        _weekDays.Enabled = isTime && isWeekly;
        _triggerDay.Enabled = isTime && isMonthly;
        _shiftId.Enabled = isTime && isShiftSpecific;
        _pollingInterval.Enabled = !isTime;
        _delayMs.Enabled = !isTime;

        _helpLabel.Text = triggerType switch
        {
            "tag_change" => "Use quando uma única tag deve disparar a captura. O evento só dispara quando a condição entra em borda válida.",
            "multiple_tags" => "Use quando o disparo depender da combinação de mais de uma tag. As condições adicionais abaixo aparecem somente neste modo.",
            "cyclic" => "Use quando quiser gravar em intervalo fixo. Nesse modo basta definir o tempo de leitura e o atraso adicional, se necessário.",
            "time_based" when isShiftAll && string.Equals(timeType, "shift_end_all", StringComparison.OrdinalIgnoreCase) => "Dispara no final de cada turno, repetindo todos os dias, usando a fonte de tempo escolhida.",
            "time_based" when isShiftAll && string.Equals(timeType, "shift_start_all", StringComparison.OrdinalIgnoreCase) => "Dispara no início de cada turno, repetindo todos os dias, usando a fonte de tempo escolhida.",
            "time_based" when isShiftSpecific && string.Equals(timeType, "shift_end", StringComparison.OrdinalIgnoreCase) => "Dispara no final do turno selecionado. Use este modo quando quiser acompanhar um turno específico todos os dias.",
            "time_based" when isShiftSpecific && string.Equals(timeType, "shift_start", StringComparison.OrdinalIgnoreCase) => "Dispara no início do turno selecionado. Use este modo quando quiser acompanhar um turno específico todos os dias.",
            "time_based" when isWeekly => "Dispara em horário fixo nos dias da semana marcados.",
            "time_based" when isMonthly => "Dispara em horário fixo no dia do mês informado.",
            "time_based" => "Dispara por horário fixo todos os dias, usando a fonte de tempo sistema ou PLC global.",
            _ => "Configure o gatilho do jeito que o processo exige."
        };
    }

    private void RefreshAliasOptions()
    {
        var aliases = GetAliases();
        var values = aliases.ToList();
        values.Insert(0, string.Empty);

        RefreshComboItems(_triggerTagSelector, values);
        RefreshComboItems(_plcYearTag, values);
        RefreshComboItems(_plcMonthTag, values);
        RefreshComboItems(_plcDayTag, values);
        RefreshComboItems(_plcHourTag, values);
        RefreshComboItems(_plcMinuteTag, values);
        RefreshComboItems(_plcSecondTag, values);
        RefreshComboColumnItems(_conditionsGrid, "TagAlias", values);
        RefreshComboColumnItems(_mappingsGrid, "SourceAlias", values);
        RefreshComboColumnItems(_matchCriteriaGrid, "SourceAlias", values);
        RefreshTriggerTagInfo();
    }

    private void RefreshTriggerTagInfo()
    {
        var selected = _triggerTagSelector.SelectedItem?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(selected))
        {
            _triggerTagInfo.Text = "Selecione uma das tags cadastradas acima para usar como gatilho principal.";
            return;
        }

        var row = FindTagRowByAlias(selected);
        if (row is null)
        {
            _triggerTagInfo.Text = "A tag selecionada não foi encontrada na grade.";
            return;
        }

        var tag = BuildTagConfigFromRow(row);
        var resolved = _tagAddressResolver.Resolve(tag);
        _triggerTagInfo.Text = string.IsNullOrWhiteSpace(resolved.CanonicalTagId)
            ? "A tag selecionada ainda não possui endereço OPC preenchido."
            : $"Entrada: {resolved.InputAddress} | Forma resolvida: {resolved.ResolvedDisplay}";
    }

    private void RefreshPersistencePanels()
    {
        var operationType = (_operationType.SelectedItem?.ToString() ?? "insert").Trim().ToLowerInvariant();
        var needsMatch = operationType is "update" or "close_open" or "upsert";
        _matchCriteriaGrid.Enabled = needsMatch;
        _limitToSingleRow.Enabled = needsMatch;
        _orderBy.Enabled = needsMatch;
        _insertIfNotFound.Enabled = operationType is "update" or "upsert";

        _operationHint.Text = operationType switch
        {
            "insert" => "Insere sempre uma nova linha. Útil para abertura de registro, batidas simples e histórico bruto.",
            "update" => "Atualiza linha já existente. Configure os critérios abaixo para localizar o registro correto.",
            "close_open" => "Fecha um registro aberto. Exemplo clássico: HoraInicio em um evento e HoraFim quando outra tag disparar.",
            "upsert" => "Tenta atualizar e, se não encontrar, insere uma nova linha. Bom para cenários mistos.",
            _ => "Escolha como este evento deve persistir no SQL."
        };
    }

    private List<string> GetAliases()
    {
        return _dataTagsGrid.Rows
            .Cast<DataGridViewRow>()
            .Where(r => !r.IsNewRow)
            .Select(r => Convert.ToString(r.Cells["Alias"].Value)?.Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .Cast<string>()
            .ToList();
    }

    private string? ResolveAliasForTagId(string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId))
        {
            return null;
        }

        foreach (DataGridViewRow row in _dataTagsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var currentTagId = _tagAddressResolver.BuildCanonicalTagId(BuildTagConfigFromRow(row));
            if (string.Equals(currentTagId, tagId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Convert.ToString(row.Cells["Alias"].Value)?.Trim();
            }
        }

        return null;
    }

    private string? ResolveTagIdFromAliasOrValue(string? aliasOrValue)
    {
        if (string.IsNullOrWhiteSpace(aliasOrValue))
        {
            return null;
        }

        var row = FindTagRowByAlias(aliasOrValue);
        if (row is not null)
        {
            return _tagAddressResolver.BuildCanonicalTagId(BuildTagConfigFromRow(row));
        }

        return aliasOrValue.Trim();
    }

    private void EnsureComboContains(ComboBox combo, string value)
    {
        if (combo.Items.Cast<object>().Any(x => string.Equals(Convert.ToString(x), value, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        combo.Items.Add(value);
    }

    private void EnsureConditionsComboContains(string value)
    {
        RefreshComboColumnItems(_conditionsGrid, "TagAlias", MergeComboValues(GetCurrentComboValues(_conditionsGrid, "TagAlias"), value));
    }

    private void EnsureMappingsComboContains(string value)
    {
        RefreshComboColumnItems(_mappingsGrid, "SourceAlias", MergeComboValues(GetCurrentComboValues(_mappingsGrid, "SourceAlias"), value));
    }

    private void EnsureMatchCriteriaComboContains(string value)
    {
        RefreshComboColumnItems(_matchCriteriaGrid, "SourceAlias", MergeComboValues(GetCurrentComboValues(_matchCriteriaGrid, "SourceAlias"), value));
    }

    private static List<string> MergeComboValues(IEnumerable<string> values, string extra)
    {
        return values
            .Concat(new[] { extra })
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .Prepend(string.Empty)
            .ToList();
    }

    private static IEnumerable<string> GetCurrentComboValues(DataGridView grid, string columnName)
    {
        if (grid.Columns[columnName] is not DataGridViewComboBoxColumn combo)
        {
            return Array.Empty<string>();
        }

        if (combo.DataSource is IEnumerable<string> source)
        {
            return source.ToList();
        }

        return Array.Empty<string>();
    }

    private static void RefreshComboItems(ComboBox combo, List<string> values)
    {
        var current = combo.SelectedItem?.ToString() ?? string.Empty;
        combo.BeginUpdate();
        combo.Items.Clear();
        combo.Items.AddRange(values.Cast<object>().ToArray());
        if (!string.IsNullOrWhiteSpace(current) && !combo.Items.Cast<object>().Any(x => string.Equals(Convert.ToString(x), current, StringComparison.OrdinalIgnoreCase)))
        {
            combo.Items.Add(current);
        }
        combo.SelectedItem = combo.Items.Cast<object>().FirstOrDefault(x => string.Equals(Convert.ToString(x), current, StringComparison.OrdinalIgnoreCase)) ?? combo.Items.Cast<object>().FirstOrDefault();
        combo.EndUpdate();
    }

    private static void RefreshComboColumnItems(DataGridView grid, string columnName, List<string> values)
    {
        if (grid.Columns[columnName] is not DataGridViewComboBoxColumn combo)
        {
            return;
        }

        var previousValues = grid.Rows
            .Cast<DataGridViewRow>()
            .Where(r => !r.IsNewRow)
            .Select(r => Convert.ToString(r.Cells[columnName].Value) ?? string.Empty)
            .ToList();

        foreach (var previous in previousValues.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            if (!values.Contains(previous, StringComparer.OrdinalIgnoreCase))
            {
                values.Add(previous);
            }
        }

        values = values
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .Prepend(string.Empty)
            .ToList();

        combo.DataSource = values;

        for (var i = 0; i < previousValues.Count; i++)
        {
            if (i < grid.Rows.Count)
            {
                grid.Rows[i].Cells[columnName].Value = previousValues[i];
            }
        }
    }

    private void SaveAndClose()
    {
        try
        {
            var dataTags = ReadDataTags();
            var tagConditions = ReadConditions();
            var mappings = ReadMappings();
            var triggerType = _triggerType.SelectedItem?.ToString() ?? "tag_change";
            var timeType = _timeType.SelectedItem?.ToString() ?? "daily";
            var selectedTag = _triggerTagSelector.SelectedItem?.ToString();

            EventConfig = new ComplexEventConfig
            {
                EventId = _eventId.Text.Trim(),
                Description = _description.Text.Trim(),
                IsActive = _isActive.Checked,
                TargetTable = _targetTable.Text.Trim(),
                Trigger = new TriggerConfig
                {
                    Type = triggerType,
                    TagId = NullIfEmpty(ResolveTagIdFromAliasOrValue(selectedTag)),
                    TriggerValue = NullIfEmpty(_triggerValue.Text),
                    TriggerCondition = _triggerCondition.SelectedItem?.ToString() ?? "equals",
                    PollingIntervalMs = (int)_pollingInterval.Value,
                    DelayMs = (int)_delayMs.Value,
                    LogicOperator = _logicOperator.SelectedItem?.ToString() ?? "AND",
                    TagConditions = tagConditions,
                    TimeType = timeType,
                    TimeSource = _timeSource.SelectedItem?.ToString() ?? "system_time",
                    PlcClock = new PlcClockConfig(),
                    TriggerTime = IsTimeBased(triggerType) ? NormalizeTime(_triggerTime.Text) : null,
                    TriggerDays = ReadWeekdays(),
                    TriggerDay = IsTimeBased(triggerType) ? (int)_triggerDay.Value : null,
                    ShiftId = IsTimeBased(triggerType) && (string.Equals(timeType, "shift_end", StringComparison.OrdinalIgnoreCase) || string.Equals(timeType, "shift_start", StringComparison.OrdinalIgnoreCase)) ? (int)_shiftId.Value : null
                },
                DataTags = dataTags,
                ColumnMapping = mappings,
                Persistence = new PersistenceConfig
                {
                    OperationType = _operationType.SelectedItem?.ToString() ?? "insert",
                    LimitToSingleRow = _limitToSingleRow.Checked,
                    OrderBy = string.IsNullOrWhiteSpace(_orderBy.Text) ? "ID DESC" : _orderBy.Text.Trim(),
                    InsertIfNotFound = _insertIfNotFound.Checked,
                    MatchCriteria = ReadMatchCriteria()
                }
            };

            ValidateEvent(EventConfig);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Evento inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private List<DataTagConfig> ReadDataTags()
    {
        var list = new List<DataTagConfig>();
        foreach (DataGridViewRow row in _dataTagsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var tag = BuildTagConfigFromRow(row);
            if (string.IsNullOrWhiteSpace(tag.Alias) && string.IsNullOrWhiteSpace(_tagAddressResolver.BuildCanonicalTagId(tag)))
            {
                continue;
            }

            list.Add(tag);
        }

        return list;
    }

    private List<TagConditionConfig> ReadConditions()
    {
        var list = new List<TagConditionConfig>();
        foreach (DataGridViewRow row in _conditionsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var aliasOrValue = Convert.ToString(row.Cells["TagAlias"].Value)?.Trim() ?? string.Empty;
            var condition = Convert.ToString(row.Cells["Condition"].Value)?.Trim() ?? "equals";
            var value = Convert.ToString(row.Cells["TriggerValue"].Value)?.Trim();
            var tagId = ResolveTagIdFromAliasOrValue(aliasOrValue);
            if (string.IsNullOrWhiteSpace(tagId))
            {
                continue;
            }

            list.Add(new TagConditionConfig
            {
                TagId = tagId,
                TriggerCondition = condition,
                TriggerValue = NullIfEmpty(value)
            });
        }

        return list;
    }

    private List<ColumnMappingConfig> ReadMappings()
    {
        var list = new List<ColumnMappingConfig>();
        foreach (DataGridViewRow row in _mappingsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var targetColumn = Convert.ToString(row.Cells["TargetColumn"].Value)?.Trim() ?? string.Empty;
            var sourceType = Convert.ToString(row.Cells["SourceType"].Value)?.Trim() ?? "tag_value";
            var sourceAlias = Convert.ToString(row.Cells["SourceAlias"].Value)?.Trim();
            var staticValue = Convert.ToString(row.Cells["StaticValue"].Value)?.Trim();
            var formula = Convert.ToString(row.Cells["Formula"].Value)?.Trim();
            if (string.IsNullOrWhiteSpace(targetColumn))
            {
                continue;
            }

            list.Add(new ColumnMappingConfig
            {
                TargetColumn = targetColumn,
                SourceType = sourceType,
                SourceAlias = NullIfEmpty(sourceAlias),
                StaticValue = NullIfEmpty(staticValue),
                Formula = NullIfEmpty(formula)
            });
        }

        return list;
    }

    private List<MatchCriterionConfig> ReadMatchCriteria()
    {
        var list = new List<MatchCriterionConfig>();
        foreach (DataGridViewRow row in _matchCriteriaGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var targetColumn = Convert.ToString(row.Cells["TargetColumn"].Value)?.Trim() ?? string.Empty;
            var sourceType = Convert.ToString(row.Cells["SourceType"].Value)?.Trim() ?? "static";
            var sourceAlias = Convert.ToString(row.Cells["SourceAlias"].Value)?.Trim();
            var staticValue = Convert.ToString(row.Cells["StaticValue"].Value)?.Trim();
            if (string.IsNullOrWhiteSpace(targetColumn))
            {
                continue;
            }

            list.Add(new MatchCriterionConfig
            {
                TargetColumn = targetColumn,
                SourceType = sourceType,
                SourceAlias = NullIfEmpty(sourceAlias),
                StaticValue = NullIfEmpty(staticValue)
            });
        }

        return list;
    }

    private List<int> ReadWeekdays()
    {
        return _weekDays.CheckedItems
            .Cast<DiaSemanaItem>()
            .Select(x => x.Codigo)
            .Distinct()
            .OrderBy(x => x)
            .ToList();
    }

    private void ValidateEvent(ComplexEventConfig eventConfig)
    {
        if (string.IsNullOrWhiteSpace(eventConfig.EventId))
        {
            throw new InvalidOperationException("O código do evento é obrigatório.");
        }

        if (string.IsNullOrWhiteSpace(eventConfig.TargetTable))
        {
            throw new InvalidOperationException("A tabela SQL é obrigatória.");
        }

        if (eventConfig.DataTags.Count == 0)
        {
            throw new InvalidOperationException("Cadastre pelo menos uma tag de dados para o evento.");
        }

        if (eventConfig.ColumnMapping.Count == 0)
        {
            throw new InvalidOperationException("Cadastre pelo menos um mapeamento de coluna para o banco.");
        }

        if (string.Equals(eventConfig.Trigger.Type, "tag_change", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(eventConfig.Trigger.TagId))
        {
            throw new InvalidOperationException("No gatilho por mudança de tag, selecione a tag principal.");
        }

        if (string.Equals(eventConfig.Trigger.Type, "multiple_tags", StringComparison.OrdinalIgnoreCase) && eventConfig.Trigger.TagConditions.Count == 0)
        {
            throw new InvalidOperationException("No gatilho com múltiplas tags, cadastre ao menos uma condição adicional.");
        }

        var isSpecificShift = string.Equals(eventConfig.Trigger.TimeType, "shift_end", StringComparison.OrdinalIgnoreCase)
            || string.Equals(eventConfig.Trigger.TimeType, "shift_start", StringComparison.OrdinalIgnoreCase);
        var isAllShiftMode = string.Equals(eventConfig.Trigger.TimeType, "shift_end_all", StringComparison.OrdinalIgnoreCase)
            || string.Equals(eventConfig.Trigger.TimeType, "shift_start_all", StringComparison.OrdinalIgnoreCase);

        if (string.Equals(eventConfig.Trigger.Type, "time_based", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(eventConfig.Trigger.TriggerTime)
            && !isSpecificShift
            && !isAllShiftMode)
        {
            throw new InvalidOperationException("No gatilho por horário, informe o horário de disparo.");
        }

        if (string.Equals(eventConfig.Trigger.Type, "time_based", StringComparison.OrdinalIgnoreCase)
            && string.Equals(eventConfig.Trigger.TimeSource, "plc_time", StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrWhiteSpace(_runtimeConfig.AgentL.PlcClock.YearTag)
                || string.IsNullOrWhiteSpace(_runtimeConfig.AgentL.PlcClock.MonthTag)
                || string.IsNullOrWhiteSpace(_runtimeConfig.AgentL.PlcClock.DayTag)
                || string.IsNullOrWhiteSpace(_runtimeConfig.AgentL.PlcClock.HourTag)
                || string.IsNullOrWhiteSpace(_runtimeConfig.AgentL.PlcClock.MinuteTag)
                || string.IsNullOrWhiteSpace(_runtimeConfig.AgentL.PlcClock.SecondTag)))
        {
            throw new InvalidOperationException("Ao usar relógio do PLC, preencha o relógio PLC global na configuração do sistema.");
        }

        if (string.Equals(eventConfig.Trigger.Type, "time_based", StringComparison.OrdinalIgnoreCase)
            && isSpecificShift
            && eventConfig.Trigger.ShiftId is null)
        {
            throw new InvalidOperationException("Selecione um turno específico para esse gatilho.");
        }

        var operationType = eventConfig.Persistence.OperationType?.Trim().ToLowerInvariant() ?? "insert";
        if ((operationType == "update" || operationType == "close_open" || operationType == "upsert") && eventConfig.Persistence.MatchCriteria.Count == 0)
        {
            throw new InvalidOperationException("Para operação SQL de atualização ou fechamento, informe pelo menos um critério para localizar a linha.");
        }
    }

    private static bool IsTimeBased(string triggerType)
    {
        return string.Equals(triggerType, "time_based", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeTime(string text)
    {
        var value = text?.Trim() ?? string.Empty;
        if (value.Length == 6 && value.All(char.IsDigit))
        {
            return value.Insert(2, ":").Insert(5, ":");
        }

        return value;
    }

    private static string? NullIfEmpty(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static void RemoveCurrentRow(DataGridView grid)
    {
        if (grid.CurrentRow is not null && !grid.CurrentRow.IsNewRow)
        {
            grid.Rows.Remove(grid.CurrentRow);
        }
    }

    private DataTagConfig BuildTagConfigFromRow(DataGridViewRow row)
    {
        var alias = Convert.ToString(row.Cells["Alias"].Value)?.Trim() ?? string.Empty;
        var mode = Convert.ToString(row.Cells["AddressMode"].Value)?.Trim() ?? GuessModeFromTag(string.Empty);
        var accessName = NullIfEmpty(Convert.ToString(row.Cells["AccessName"].Value));
        var legacyAddress = NullIfEmpty(Convert.ToString(row.Cells["LegacyAddress"].Value));
        var browsePath = NullIfEmpty(Convert.ToString(row.Cells["OpcBrowsePath"].Value));
        var nodeId = NullIfEmpty(Convert.ToString(row.Cells["OpcNodeId"].Value));

        var temp = new DataTagConfig
        {
            Alias = alias,
            AddressMode = mode,
            AccessName = accessName,
            LegacyAddress = legacyAddress,
            OpcBrowsePath = browsePath,
            OpcNodeId = nodeId,
            TagId = string.Empty
        };

        return new DataTagConfig
        {
            Alias = alias,
            AddressMode = mode,
            AccessName = accessName,
            LegacyAddress = legacyAddress,
            OpcBrowsePath = browsePath,
            OpcNodeId = nodeId,
            TagId = _tagAddressResolver.BuildCanonicalTagId(temp)
        };
    }

    private DataGridViewRow? FindTagRowByAlias(string? alias)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            return null;
        }

        return _dataTagsGrid.Rows
            .Cast<DataGridViewRow>()
            .FirstOrDefault(row =>
                !row.IsNewRow &&
                string.Equals(Convert.ToString(row.Cells["Alias"].Value)?.Trim(), alias.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private void LoadSelectedTagPreview()
    {
        if (_dataTagsGrid.CurrentRow is null || _dataTagsGrid.CurrentRow.IsNewRow)
        {
            _tagTestInput.Clear();
            _tagTestResolved.Clear();
            _tagTestValue.Clear();
            _tagTestError.Clear();
            return;
        }

        var tag = BuildTagConfigFromRow(_dataTagsGrid.CurrentRow);
        var resolved = _tagAddressResolver.Resolve(tag);
        _tagTestInput.Text = resolved.InputAddress;
        _tagTestResolved.Text = resolved.ResolvedDisplay;
        _tagTestValue.Clear();
        _tagTestError.Text = resolved.Details;
    }

    private async Task TestSelectedTagAsync()
    {
        if (_dataTagsGrid.CurrentRow is null || _dataTagsGrid.CurrentRow.IsNewRow)
        {
            MessageBox.Show(this, "Selecione uma tag para testar.", "Teste de tag", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var tag = BuildTagConfigFromRow(_dataTagsGrid.CurrentRow);
        var resolved = _tagAddressResolver.Resolve(tag);
        _tagTestInput.Text = resolved.InputAddress;
        _tagTestResolved.Text = resolved.ResolvedDisplay;
        _tagTestValue.Text = "Lendo...";
        _tagTestError.Clear();

        try
        {
            var result = await _tagTestService.ProbeAsync(_runtimeConfig, tag, _dataRoot);
            _tagTestInput.Text = result.InputAddress;
            _tagTestResolved.Text = result.ResolvedAddress;
            _tagTestValue.Text = string.IsNullOrWhiteSpace(result.ValueText) ? "(sem valor)" : result.ValueText;
            _tagTestError.Text = string.IsNullOrWhiteSpace(result.ErrorText) ? "Sem erro." : result.ErrorText;
        }
        catch (Exception ex)
        {
            _tagTestValue.Clear();
            _tagTestError.Text = ex.Message;
        }
    }

    private static string GuessModeFromTag(string? tagId)
    {
        var value = (tagId ?? string.Empty).Trim();
        if (value.StartsWith("ns=", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("i=", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("s=", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("g=", StringComparison.OrdinalIgnoreCase))
        {
            return "node_id";
        }

        if (value.StartsWith("[", StringComparison.OrdinalIgnoreCase) && value.Contains(']') && value.Contains(','))
        {
            return "legacy_siemens";
        }

        if (value.Contains('/'))
        {
            return "browse_path";
        }

        return "legacy_siemens";
    }

    private static string ExtractAccessName(string? tagId)
    {
        var value = (tagId ?? string.Empty).Trim();
        if (!value.StartsWith("[", StringComparison.OrdinalIgnoreCase) || !value.Contains(']'))
        {
            return string.Empty;
        }

        var end = value.IndexOf(']');
        return end > 1 ? value[1..end] : string.Empty;
    }

    private static string ExtractLegacyAddress(string? tagId)
    {
        var value = (tagId ?? string.Empty).Trim();
        if (!value.StartsWith("[", StringComparison.OrdinalIgnoreCase) || !value.Contains(']'))
        {
            return string.Empty;
        }

        var end = value.IndexOf(']');
        return end >= 0 && end + 1 < value.Length ? value[(end + 1)..] : string.Empty;
    }

    private static void ConfigureReadOnlyBox(TextBox box, int height = 28)
    {
        box.ReadOnly = true;
        box.Dock = DockStyle.Fill;
        box.Multiline = height > 40;
        box.Height = height;
        box.ScrollBars = box.Multiline ? ScrollBars.Vertical : ScrollBars.Horizontal;
        box.BackColor = Color.White;
    }

    private static ComplexEventConfig BuildDefault()
    {
        return new ComplexEventConfig
        {
            EventId = "Novo_Evento",
            Description = "Descreva o que este evento grava.",
            IsActive = true,
            TargetTable = "TabelaDestino",
            Trigger = new TriggerConfig
            {
                Type = "tag_change",
                TriggerCondition = "equals",
                PollingIntervalMs = 1000,
                DelayMs = 0,
                LogicOperator = "AND",
                TimeType = "daily",
                TimeSource = "system_time",
                PlcClock = new PlcClockConfig(),
                TriggerTime = "07:00:00",
                TriggerDays = []
            },
            DataTags =
            [
                new DataTagConfig { TagId = "[PLC_DEMO]DB100,INT0", Alias = "Valor1", AddressMode = "legacy_siemens", AccessName = "PLC_DEMO", LegacyAddress = "DB100,INT0" }
            ],
            ColumnMapping =
            [
                new ColumnMappingConfig { TargetColumn = "DataHora", SourceType = "event_timestamp" },
                new ColumnMappingConfig { TargetColumn = "Valor", SourceType = "tag_value", SourceAlias = "Valor1" }
            ],
            Persistence = new PersistenceConfig
            {
                OperationType = "insert",
                LimitToSingleRow = true,
                OrderBy = "ID DESC",
                InsertIfNotFound = false,
                MatchCriteria = []
            }
        };
    }

    private sealed record DiaSemanaItem(int Codigo, string Texto)
    {
        public override string ToString() => Texto;
    }
}
