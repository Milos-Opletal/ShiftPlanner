using ShiftPlanner.Engine;
using ShiftPlanner.IO;
using ShiftPlanner.Models;
using ShiftPlanner.Rules;

namespace ShiftPlanner.UI;

public class MainForm : Form
{
    private Generator _generator = CreateEmptyGenerator();
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly List<Certification> _certifications = new();
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 250 };
    private Schedule? _displayedSchedule;
    private bool _updatingUi;

    // --- Tab 1: Nastavení & Spuštění ---
    private TextBox _txtName = null!;
    private NumericUpDown _numDays = null!;
    private ComboBox _cmbStartWeekday = null!;
    private ComboBox _cmbMode = null!;
    private NumericUpDown _numLimit = null!;
    private NumericUpDown _numTimeout = null!;
    private NumericUpDown _numWorkers = null!;
    private NumericUpDown _numMaxStored = null!;
    private TextBox _txtSenderEmail = null!;
    private TextBox _txtApiKey = null!;
    private Label _lblStatus = null!;
    private ListBox _lstWorkers = null!;

    // --- Tab 2: Atestace & Lékaři ---
    private ListBox _lstCerts = null!;
    private TextBox _txtNewCert = null!;
    private ListBox _lstDoctors = null!;
    private TextBox _txtDocName = null!;
    private TextBox _txtDocEmail = null!;
    private CheckedListBox _chkDocCerts = null!;
    private DataGridView _gridAvail = null!;

    // --- Tab 3: Požadavky směn ---
    private NumericUpDown _numBulkDay = null!;
    private NumericUpDown _numBulkNight = null!;
    private ComboBox _cmbBulkCert = null!;
    private ComboBox _cmbBulkCertShift = null!;
    private NumericUpDown _numBulkCertCount = null!;
    private DataGridView _gridShifts = null!;

    // --- Tab 4: Pravidla ---
    private ListBox _lstRules = null!;
    private ComboBox _cmbRuleType = null!;
    private ComboBox _cmbRuleDoctor = null!;
    private ComboBox _cmbRuleDoctorB = null!;
    private CheckedListBox _chkRulePartners = null!;
    private NumericUpDown _numRuleValue = null!;
    private NumericUpDown _numRuleStartDay = null!;
    private NumericUpDown _numRuleEndDay = null!;
    private ComboBox _cmbRuleShift = null!;
    private ComboBox _cmbRuleDaysMode = null!;
    private Button _btnSaveRule = null!;
    private Button _btnDeleteRule = null!;

    // --- Tab 5: Výsledky ---
    private NumericUpDown _numSolutionIndex = null!;
    private Label _lblResultsInfo = null!;
    private TextBox _txtScheduleOutput = null!;

    public MainForm()
    {
        Text = "Plánování služeb lékařů v nemocnici";
        Width = 980;
        Height = 680;
        StartPosition = FormStartPosition.CenterScreen;

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildRunTab());
        tabs.TabPages.Add(BuildDoctorsTab());
        tabs.TabPages.Add(BuildShiftsTab());
        tabs.TabPages.Add(BuildRulesTab());
        tabs.TabPages.Add(BuildResultsTab());
        Controls.Add(tabs);

        _statusTimer.Tick += (_, _) => RefreshStatus();
        _statusTimer.Start();

        FormClosing += (_, _) =>
        {
            _statusTimer.Stop();
            _generator.Dispose();
        };

        LoadGeneratorIntoUi(_generator);
    }

    // =========================================================================
    // TAB 1: Nastavení & Spuštění
    // =========================================================================

    private TabPage BuildRunTab()
    {
        var page = new TabPage("Nastavení & Spuštění");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 6, ColumnCount = 1, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Row 0: Scenario file actions
        var rowPreset = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var btnNew = new Button { Text = "Nový scénář", AutoSize = true };
        btnNew.Click += (_, _) => NewScenario();
        var btnLoadJson = new Button { Text = "Načíst...", AutoSize = true };
        btnLoadJson.Click += (_, _) => LoadJsonDialog();
        var btnSaveJson = new Button { Text = "Uložit...", AutoSize = true };
        btnSaveJson.Click += (_, _) => SaveJsonDialog();
        rowPreset.Controls.AddRange([btnNew, btnLoadJson, btnSaveJson]);

        // Row 1: Problem basics
        var rowProblem = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        _txtName = new TextBox { Width = 260 };
        _txtName.TextChanged += (_, _) => { if (!_updatingUi) _generator.ProblemName = _txtName.Text; };
        _numDays = new NumericUpDown { Minimum = 1, Maximum = 60, Value = 7, Width = 60 };
        _numDays.ValueChanged += (_, _) => OnDayCountChanged();
        _cmbStartWeekday = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        foreach (var wd in Enum.GetValues<Weekday>()) _cmbStartWeekday.Items.Add(new Choice<Weekday>(wd, CzechWeekday(wd)));
        _cmbStartWeekday.SelectedIndexChanged += (_, _) => { if (!_updatingUi && _cmbStartWeekday.SelectedItem is Choice<Weekday> c) { _generator.StartWeekday = c.Value; RefreshShiftsGrid(); RefreshSelectedDoctorAvailability(); } };
        rowProblem.Controls.AddRange([
            new Label { Text = "Název:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _txtName,
            new Label { Text = "Dnů:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _numDays,
            new Label { Text = "První den:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _cmbStartWeekday
        ]);

        // Row 2: Engine config
        var rowEngine = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        _cmbMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 175 };
        _cmbMode.Items.AddRange([
            new Choice<RunMode>(RunMode.Unlimited, "Bez omezení"),
            new Choice<RunMode>(RunMode.Limit, "Omezení počtu řešení"),
            new Choice<RunMode>(RunMode.Timeout, "Časový limit")
        ]);
        _cmbMode.SelectedIndexChanged += (_, _) =>
        {
            if (!_updatingUi && _cmbMode.SelectedItem is Choice<RunMode> c)
                _generator.Config.Mode = c.Value;
            UpdateModeInputStates();
        };
        _numLimit = new NumericUpDown { Minimum = 1, Maximum = 100_000_000, Value = 10, Width = 90 };
        _numLimit.ValueChanged += (_, _) => { if (!_updatingUi) _generator.Config.SolutionLimit = (long)_numLimit.Value; };
        _numTimeout = new NumericUpDown { Minimum = 1, Maximum = 86400, DecimalPlaces = 1, Value = 10, Width = 75 };
        _numTimeout.ValueChanged += (_, _) => { if (!_updatingUi) _generator.Config.TimeoutSeconds = (double)_numTimeout.Value; };
        _numWorkers = new NumericUpDown { Minimum = 1, Maximum = 64, Value = Math.Max(1, Environment.ProcessorCount), Width = 60 };
        _numWorkers.ValueChanged += (_, _) => { if (!_updatingUi) _generator.Config.WorkerCount = (int)_numWorkers.Value; };
        _numMaxStored = new NumericUpDown { Minimum = 1, Maximum = 100_000, Value = 1000, Width = 75 };
        _numMaxStored.ValueChanged += (_, _) => { if (!_updatingUi) _generator.Config.MaxStoredSolutions = (int)_numMaxStored.Value; };
        rowEngine.Controls.AddRange([
            new Label { Text = "Režim:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _cmbMode,
            new Label { Text = "Počet řešení:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _numLimit,
            new Label { Text = "Časový limit (s):", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _numTimeout,
            new Label { Text = "Max. vláken:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _numWorkers,
            new Label { Text = "Uložit max. rozpisů:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _numMaxStored
        ]);

        // Row 3: Brevo email settings
        var rowEmail = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        _txtSenderEmail = new TextBox { Width = 210, Text = _settings.SenderEmail, PlaceholderText = "rozpis@vasedomena.cz" };
        _txtApiKey = new TextBox { Width = 230, Text = _settings.EmailApiKey, UseSystemPasswordChar = true, PlaceholderText = "Brevo API klíč" };
        var btnSaveEmail = new Button { Text = "Uložit nastavení e-mailu", AutoSize = true };
        btnSaveEmail.Click += (_, _) => SaveEmailSettings();
        rowEmail.Controls.AddRange([
            new Label { Text = "E-mail odesílatele (Brevo):", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _txtSenderEmail,
            new Label { Text = "API klíč:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _txtApiKey,
            btnSaveEmail
        ]);

        // Row 4: Runtime controls
        var rowControls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var btnStart = new Button { Text = "Spustit", AutoSize = true };
        btnStart.Click += (_, _) => RunWithValidation(() => _generator.Start());
        var btnPause = new Button { Text = "Pozastavit", AutoSize = true };
        btnPause.Click += (_, _) => _generator.Pause();
        var btnResume = new Button { Text = "Pokračovat (Resume)", AutoSize = true };
        btnResume.Click += (_, _) => _generator.Resume();
        var btnRestart = new Button { Text = "Restartovat", AutoSize = true };
        btnRestart.Click += (_, _) => RunWithValidation(() => _generator.Restart());
        var btnStop = new Button { Text = "Ukončit výpočet", AutoSize = true };
        btnStop.Click += (_, _) => _generator.Stop();
        var btnValidate = new Button { Text = "Zkontrolovat zadání", AutoSize = true };
        btnValidate.Click += (_, _) => ShowValidation(_generator.Validate(), showOk: true);
        rowControls.Controls.AddRange([btnStart, btnPause, btnResume, btnRestart, btnStop, btnValidate]);

        // Row 5: Live status + worker list
        var statusPanel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        statusPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        statusPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _lblStatus = new Label { AutoSize = true, Margin = new Padding(0, 6, 0, 6) };
        _lstWorkers = new ListBox { Dock = DockStyle.Fill };
        statusPanel.Controls.Add(_lblStatus, 0, 0);
        statusPanel.Controls.Add(_lstWorkers, 0, 1);

        layout.Controls.Add(rowPreset, 0, 0);
        layout.Controls.Add(rowProblem, 0, 1);
        layout.Controls.Add(rowEngine, 0, 2);
        layout.Controls.Add(rowEmail, 0, 3);
        layout.Controls.Add(rowControls, 0, 4);
        layout.Controls.Add(statusPanel, 0, 5);

        page.Controls.Add(layout);
        return page;
    }

    // =========================================================================
    // TAB 2: Atestace & Lékaři
    // =========================================================================

    private TabPage BuildDoctorsTab()
    {
        var page = new TabPage("Atestace & Lékaři");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Col 0: Certifications
        var certPanel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1 };
        certPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        certPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        certPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        certPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _lstCerts = new ListBox { Dock = DockStyle.Fill };
        _txtNewCert = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Název atestace" };
        var certBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var btnAddCert = new Button { Text = "Přidat", AutoSize = true };
        btnAddCert.Click += (_, _) => AddCertification();
        var btnDelCert = new Button { Text = "Smazat", AutoSize = true };
        btnDelCert.Click += (_, _) => DeleteSelectedCertification();
        certBtns.Controls.AddRange([btnAddCert, btnDelCert]);
        certPanel.Controls.Add(new Label { Text = "Atestace:", AutoSize = true }, 0, 0);
        certPanel.Controls.Add(_lstCerts, 0, 1);
        certPanel.Controls.Add(_txtNewCert, 0, 2);
        certPanel.Controls.Add(certBtns, 0, 3);

        // Col 1: Doctors list
        var docListPanel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        docListPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        docListPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        docListPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _lstDoctors = new ListBox { Dock = DockStyle.Fill };
        _lstDoctors.SelectedIndexChanged += (_, _) => RefreshSelectedDoctorEditor();
        var docBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var btnAddDoc = new Button { Text = "Přidat lékaře", AutoSize = true };
        btnAddDoc.Click += (_, _) => AddDoctor();
        var btnDelDoc = new Button { Text = "Smazat", AutoSize = true };
        btnDelDoc.Click += (_, _) => DeleteSelectedDoctor();
        docBtns.Controls.AddRange([btnAddDoc, btnDelDoc]);
        docListPanel.Controls.Add(new Label { Text = "Lékaři:", AutoSize = true }, 0, 0);
        docListPanel.Controls.Add(_lstDoctors, 0, 1);
        docListPanel.Controls.Add(docBtns, 0, 2);

        // Col 2: Selected doctor detail + availability grid
        var detailPanel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1 };
        detailPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 95));
        detailPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var docProps = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        _txtDocName = new TextBox { Width = 170 };
        _txtDocName.TextChanged += (_, _) => UpdateSelectedDoctorName();
        _txtDocEmail = new TextBox { Width = 210, PlaceholderText = "lekar@nemocnice.cz" };
        _txtDocEmail.TextChanged += (_, _) => { if (!_updatingUi && SelectedDoctor is { } d) d.Email = _txtDocEmail.Text.Trim(); };
        docProps.Controls.AddRange([
            new Label { Text = "Jméno:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _txtDocName,
            new Label { Text = "E-mail:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _txtDocEmail
        ]);

        _chkDocCerts = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true };
        _chkDocCerts.ItemCheck += (_, e) => OnDoctorCertToggled(e);

        var quickAvail = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        quickAvail.Controls.Add(new Label { Text = "Dostupnost:", AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
        quickAvail.Controls.Add(MakeQuickButton("Vše", (_, _) => SetSelectedDoctorAvailability(_ => new DayShifts(true, true))));
        quickAvail.Controls.Add(MakeQuickButton("Jen denní", (_, _) => SetSelectedDoctorAvailability(_ => new DayShifts(true, false))));
        quickAvail.Controls.Add(MakeQuickButton("Jen noční", (_, _) => SetSelectedDoctorAvailability(_ => new DayShifts(false, true))));
        quickAvail.Controls.Add(MakeQuickButton("Všední dny", (_, _) => SetSelectedDoctorAvailability(d => IsWeekend(d) ? new DayShifts(false, false) : new DayShifts(true, true))));
        quickAvail.Controls.Add(MakeQuickButton("Pref. denní", (_, _) => SetSelectedDoctorAvailability(_ => new DayShifts(ShiftAvailability.Preferred, ShiftAvailability.Available))));
        quickAvail.Controls.Add(MakeQuickButton("Pref. noční", (_, _) => SetSelectedDoctorAvailability(_ => new DayShifts(ShiftAvailability.Available, ShiftAvailability.Preferred))));
        quickAvail.Controls.Add(MakeQuickButton("Nic", (_, _) => SetSelectedDoctorAvailability(_ => new DayShifts(false, false))));

        _gridAvail = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        _gridAvail.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Den", ReadOnly = true });
        _gridAvail.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Denní" });
        _gridAvail.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Pref. denní" });
        _gridAvail.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Noční" });
        _gridAvail.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Pref. noční" });
        _gridAvail.CurrentCellDirtyStateChanged += (_, _) => { if (_gridAvail.IsCurrentCellDirty) _gridAvail.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _gridAvail.CellValueChanged += (_, e) => OnAvailabilityCellChanged(e);

        detailPanel.Controls.Add(docProps, 0, 0);
        detailPanel.Controls.Add(_chkDocCerts, 0, 1);
        detailPanel.Controls.Add(quickAvail, 0, 2);
        detailPanel.Controls.Add(_gridAvail, 0, 3);

        layout.Controls.Add(certPanel, 0, 0);
        layout.Controls.Add(docListPanel, 1, 0);
        layout.Controls.Add(detailPanel, 2, 0);
        page.Controls.Add(layout);
        return page;
    }

    // =========================================================================
    // TAB 3: Požadavky směn
    // =========================================================================

    private TabPage BuildShiftsTab()
    {
        var page = new TabPage("Požadavky směn");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var bulkRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        _numBulkDay = new NumericUpDown { Minimum = 0, Maximum = 50, Value = 1, Width = 55 };
        _numBulkNight = new NumericUpDown { Minimum = 0, Maximum = 50, Value = 1, Width = 55 };
        bulkRow.Controls.AddRange([
            new Label { Text = "Denní počet:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _numBulkDay,
            new Label { Text = "Noční počet:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _numBulkNight,
            MakeQuickButton("Na všechny dny", (_, _) => ApplyBulkHeadcount(_ => true)),
            MakeQuickButton("Na všední dny", (_, _) => ApplyBulkHeadcount(d => !IsWeekend(d))),
            MakeQuickButton("Na víkendy", (_, _) => ApplyBulkHeadcount(IsWeekend))
        ]);

        var certRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        _cmbBulkCert = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        _cmbBulkCertShift = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        _cmbBulkCertShift.Items.AddRange(["Obě směny", "Jen denní", "Jen noční"]);
        _cmbBulkCertShift.SelectedIndex = 0;
        _numBulkCertCount = new NumericUpDown { Minimum = 0, Maximum = 20, Value = 1, Width = 55 };
        certRow.Controls.AddRange([
            new Label { Text = "Atestace:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _cmbBulkCert,
            new Label { Text = "Směna:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _cmbBulkCertShift,
            new Label { Text = "Min. počet:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _numBulkCertCount,
            MakeQuickButton("Na všechny dny", (_, _) => ApplyCertRequirement(allDays: true)),
            MakeQuickButton("Na vybraný den", (_, _) => ApplyCertRequirement(allDays: false)),
            MakeQuickButton("Smazat atestace", (_, _) => ClearCertRequirements())
        ]);

        _gridShifts = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        _gridShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Den", ReadOnly = true });
        _gridShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Denní počet" });
        _gridShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Noční počet" });
        _gridShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Atestace (denní)", ReadOnly = true });
        _gridShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Atestace (noční)", ReadOnly = true });
        _gridShifts.CellEndEdit += (_, e) => OnShiftGridEdited(e);

        layout.Controls.Add(bulkRow, 0, 0);
        layout.Controls.Add(certRow, 0, 1);
        layout.Controls.Add(_gridShifts, 0, 2);
        page.Controls.Add(layout);
        return page;
    }

    // =========================================================================
    // TAB 4: Pravidla
    // =========================================================================

    private TabPage BuildRulesTab()
    {
        var page = new TabPage("Pravidla");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));

        // Left: Active rules list
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _lstRules = new ListBox { Dock = DockStyle.Fill };
        _lstRules.SelectedIndexChanged += (_, _) => LoadSelectedRuleIntoEditor();
        left.Controls.Add(new Label { Text = "Aktivní pravidla (kliknutím vyberte k úpravě):", AutoSize = true }, 0, 0);
        left.Controls.Add(_lstRules, 0, 1);

        // Right: Add / Edit / Delete rule form
        var right = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        _cmbRuleType = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
        _cmbRuleType.Items.AddRange([
            new Choice<string>("MaxOneShiftPerDay", "Max 1 služba denně"),
            new Choice<string>("NoDayAfterNight", "Bez denní služby po noční"),
            new Choice<string>("NoConsecutiveNights", "Bez dvou nočních služeb po sobě"),
            new Choice<string>("MaxConsecutiveWorkDays", "Max počet pracovních dnů v řadě"),
            new Choice<string>("MaxShifts", "Maximální počet služeb v období"),
            new Choice<string>("MinShifts", "Minimální počet služeb v období"),
            new Choice<string>("MustWorkWithAny", "Smí sloužit jen s vybranými lékaři"),
            new Choice<string>("CannotWorkTogether", "Dva lékaři nesmí sloužit společně")
        ]);
        _cmbRuleType.SelectedIndex = 0;
        _cmbRuleType.SelectedIndexChanged += (_, _) => UpdateRuleInputStates();

        _cmbRuleDoctor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
        _cmbRuleDoctorB = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
        _chkRulePartners = new CheckedListBox { Width = 280, Height = 90, CheckOnClick = true };
        _numRuleValue = new NumericUpDown { Minimum = 1, Maximum = 100, Value = 2, Width = 80 };
        _numRuleStartDay = new NumericUpDown { Minimum = 1, Maximum = 60, Value = 1, Width = 80 };
        _numRuleEndDay = new NumericUpDown { Minimum = 1, Maximum = 60, Value = 7, Width = 80 };
        _cmbRuleShift = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        _cmbRuleShift.Items.AddRange(["Libovolná směna", "Jen denní", "Jen noční"]);
        _cmbRuleShift.SelectedIndex = 0;
        _cmbRuleDaysMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        _cmbRuleDaysMode.Items.AddRange(["Všechny dny", "Jen všední dny", "Jen víkendy"]);
        _cmbRuleDaysMode.SelectedIndex = 0;

        var ruleButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
        var btnAddRule = new Button { Text = "Přidat nové", AutoSize = true };
        btnAddRule.Click += (_, _) => AddRuleFromUi();
        _btnSaveRule = new Button { Text = "Uložit změny", AutoSize = true, Enabled = false };
        _btnSaveRule.Click += (_, _) => SaveSelectedRuleFromUi();
        _btnDeleteRule = new Button { Text = "Smazat", AutoSize = true, Enabled = false };
        _btnDeleteRule.Click += (_, _) => DeleteSelectedRule();
        ruleButtons.Controls.AddRange([btnAddRule, _btnSaveRule, _btnDeleteRule]);

        right.Controls.AddRange([
            new Label { Text = "Typ pravidla:", AutoSize = true }, _cmbRuleType,
            new Label { Text = "Lékař:", AutoSize = true }, _cmbRuleDoctor,
            new Label { Text = "Druhý lékař (nesmí sloužit společně):", AutoSize = true }, _cmbRuleDoctorB,
            new Label { Text = "Povolení kolegové (smí sloužit jen s):", AutoSize = true }, _chkRulePartners,
            new Label { Text = "Počet (min / max služeb nebo dnů):", AutoSize = true }, _numRuleValue,
            new Label { Text = "Od dne / Do dne:", AutoSize = true }, _numRuleStartDay, _numRuleEndDay,
            new Label { Text = "Typ směny (pro min / max počet služeb):", AutoSize = true }, _cmbRuleShift,
            new Label { Text = "Platnost pravidla (nesmí sloužit společně):", AutoSize = true }, _cmbRuleDaysMode,
            ruleButtons
        ]);

        layout.Controls.Add(left, 0, 0);
        layout.Controls.Add(right, 1, 0);
        page.Controls.Add(layout);
        return page;
    }

    // =========================================================================
    // TAB 5: Výsledky
    // =========================================================================

    private TabPage BuildResultsTab()
    {
        var page = new TabPage("Výsledky");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        _numSolutionIndex = new NumericUpDown { Minimum = 1, Maximum = 1, Value = 1, Width = 75 };
        _numSolutionIndex.ValueChanged += (_, _) => ShowSelectedSolution();
        var btnRefresh = new Button { Text = "Načíst řešení", AutoSize = true };
        btnRefresh.Click += (_, _) => RefreshResultsView();
        var btnBest = new Button { Text = "Zobrazit nejlepší", AutoSize = true };
        btnBest.Click += (_, _) => ShowBestSolution();
        var btnExport = new Button { Text = "Export CSV...", AutoSize = true };
        btnExport.Click += (_, _) => ExportCsvDialog();
        var btnSendEmails = new Button { Text = "Odeslat rozpis e-mailem", AutoSize = true };
        btnSendEmails.Click += async (_, _) => await SendScheduleEmailsAsync(btnSendEmails);
        _lblResultsInfo = new Label { AutoSize = true, Margin = new Padding(10, 6, 0, 0) };
        bar.Controls.AddRange([
            new Label { Text = "Řešení #:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) },
            _numSolutionIndex, btnRefresh, btnBest, btnExport, btnSendEmails, _lblResultsInfo
        ]);

        _txtScheduleOutput = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = new Font(FontFamily.GenericMonospace, 9.5f)
        };

        layout.Controls.Add(bar, 0, 0);
        layout.Controls.Add(_txtScheduleOutput, 0, 1);
        page.Controls.Add(layout);
        return page;
    }

    // =========================================================================
    // Loading / Syncing state <-> UI
    // =========================================================================

    private void NewScenario()
    {
        _generator.Dispose();
        _generator = CreateEmptyGenerator();
        LoadGeneratorIntoUi(_generator);
    }

    private static Generator CreateEmptyGenerator()
    {
        var g = new Generator { ProblemName = "Nové zadání", DayCount = 7, StartWeekday = Weekday.Monday };
        g.SetUniformRequirement(1);
        return g;
    }

    private void LoadGeneratorIntoUi(Generator g)
    {
        _updatingUi = true;

        _txtName.Text = g.ProblemName;
        _numDays.Value = Math.Clamp(g.DayCount, 1, 60);
        SelectChoice(_cmbStartWeekday, g.StartWeekday);
        SelectChoice(_cmbMode, g.Config.Mode);
        _numLimit.Value = Math.Clamp(g.Config.SolutionLimit, 1, 100_000_000);
        _numTimeout.Value = Math.Clamp((decimal)g.Config.TimeoutSeconds, 1, 86400);
        _numWorkers.Value = Math.Clamp(g.Config.WorkerCount, 1, 64);
        _numMaxStored.Value = Math.Clamp(g.Config.MaxStoredSolutions, 1, 100_000);

        _certifications.Clear();
        var discoveredCerts = g.Doctors.SelectMany(d => d.Certifications)
            .Concat(g.DayRequirements.SelectMany(dr =>
                dr.DayShift.RequiredCertifications.Keys.Concat(dr.NightShift.RequiredCertifications.Keys)))
            .Distinct()
            .OrderBy(c => c.Id);
        _certifications.AddRange(discoveredCerts);

        _updatingUi = false;

        RefreshCertLists();
        RefreshDoctorLists();
        RefreshShiftsGrid();
        RefreshRulesList();
        UpdateModeInputStates();
        UpdateRuleInputStates();
        RefreshStatus();
        _displayedSchedule = null;
        _txtScheduleOutput.Clear();
        _lblResultsInfo.Text = string.Empty;
    }

    private void OnDayCountChanged()
    {
        if (_updatingUi) return;
        int newDays = (int)_numDays.Value;
        _generator.DayCount = newDays;

        foreach (var doc in _generator.Doctors)
        {
            while (doc.Availability.Count < newDays) doc.Availability.Add(new DayShifts(true, true));
            while (doc.Availability.Count > newDays) doc.Availability.RemoveAt(doc.Availability.Count - 1);
        }

        while (_generator.DayRequirements.Count < newDays)
            _generator.DayRequirements.Add(new DayRequirement(new ShiftRequirement(1), new ShiftRequirement(1)));
        while (_generator.DayRequirements.Count > newDays)
            _generator.DayRequirements.RemoveAt(_generator.DayRequirements.Count - 1);

        _numRuleEndDay.Value = Math.Clamp(_numRuleEndDay.Value, 1, newDays);
        RefreshSelectedDoctorAvailability();
        RefreshShiftsGrid();
    }

    // --- Run & Status ---

    private void RunWithValidation(Func<ValidationResult> action)
    {
        try
        {
            var val = action();
            if (!val.IsValid) ShowValidation(val, showOk: false);
            RefreshStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Chyba", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static void ShowValidation(ValidationResult val, bool showOk)
    {
        if (val.IsValid)
        {
            if (showOk) MessageBox.Show("Validace OK – nebyly nalezeny žádné zjevné rozpory.", "Validace");
            return;
        }
        MessageBox.Show(string.Join(Environment.NewLine, val.Errors), "Zadání nelze splnit", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void RefreshStatus()
    {
        var st = _generator.GetStatus();
        _lblStatus.Text =
            $"Stav: {CzechEngineState(st.State)} | Režim: {CzechRunMode(st.Mode)} | Čas: {st.Elapsed.TotalSeconds:F2} s\n" +
            $"Nalezeno řešení: {st.TotalSolutionsFound:N0} | Uzly: {st.TotalNodesExplored:N0} | Fronta: {st.CompletedWorkItems}/{st.TotalWorkItems}\n" +
            $"Důvod: {(string.IsNullOrEmpty(st.StopReason) ? "-" : st.StopReason)} | Log: {st.LogFilePath ?? "-"}";

        _lstWorkers.BeginUpdate();
        _lstWorkers.Items.Clear();
        foreach (var w in st.Workers)
            _lstWorkers.Items.Add($"Vlákno {w.WorkerId} (TID={w.ManagedThreadId}): {CzechWorkerState(w.State),-11} | Úloh: {w.WorkItemsProcessed,4} | Uzlů: {w.NodesExplored,10:N0} | Řešení: {w.SolutionsFound,8:N0}");
        _lstWorkers.EndUpdate();
    }

    // --- Certifications & Doctors ---

    private Doctor? SelectedDoctor => _lstDoctors.SelectedItem as Doctor;

    private void RefreshCertLists()
    {
        _lstCerts.Items.Clear();
        _cmbBulkCert.Items.Clear();
        foreach (var cert in _certifications)
        {
            _lstCerts.Items.Add(cert);
            _cmbBulkCert.Items.Add(cert);
        }
        if (_cmbBulkCert.Items.Count > 0) _cmbBulkCert.SelectedIndex = 0;
        RefreshSelectedDoctorEditor();
    }

    private void AddCertification()
    {
        string name = _txtNewCert.Text.Trim();
        if (string.IsNullOrEmpty(name)) return;
        int nextId = _certifications.Count > 0 ? _certifications.Max(c => c.Id) + 1 : 1;
        _certifications.Add(new Certification(nextId, name));
        _txtNewCert.Clear();
        RefreshCertLists();
    }

    private void DeleteSelectedCertification()
    {
        if (_lstCerts.SelectedItem is not Certification cert) return;
        _certifications.Remove(cert);
        foreach (var doc in _generator.Doctors) doc.Certifications.Remove(cert);
        foreach (var req in _generator.DayRequirements)
        {
            req.DayShift.RequiredCertifications.Remove(cert);
            req.NightShift.RequiredCertifications.Remove(cert);
        }
        RefreshCertLists();
        RefreshShiftsGrid();
    }

    private void RefreshDoctorLists()
    {
        var prev = SelectedDoctor;
        var ordered = _generator.Doctors.OrderBy(d => d.Id).ToList();

        _lstDoctors.Items.Clear();
        foreach (var d in ordered) _lstDoctors.Items.Add(d);
        if (prev != null && _lstDoctors.Items.Contains(prev)) _lstDoctors.SelectedItem = prev;
        else if (_lstDoctors.Items.Count > 0) _lstDoctors.SelectedIndex = 0;

        // Sync rule doctor dropdowns
        _cmbRuleDoctor.Items.Clear();
        _cmbRuleDoctor.Items.Add("(Všichni)");
        _cmbRuleDoctorB.Items.Clear();
        _chkRulePartners.Items.Clear();
        foreach (var d in ordered)
        {
            _cmbRuleDoctor.Items.Add(d);
            _cmbRuleDoctorB.Items.Add(d);
            _chkRulePartners.Items.Add(d);
        }
        _cmbRuleDoctor.SelectedIndex = 0;
        if (_cmbRuleDoctorB.Items.Count > 0) _cmbRuleDoctorB.SelectedIndex = 0;

        RefreshSelectedDoctorEditor();
    }

    private void AddDoctor()
    {
        int nextId = _generator.Doctors.Count > 0 ? _generator.Doctors.Max(d => d.Id) + 1 : 0;
        var doc = new Doctor(nextId, $"Lékař {nextId + 1}");
        for (int d = 0; d < _generator.DayCount; d++)
            doc.Availability.Add(new DayShifts(true, true));
        _generator.Doctors.Add(doc);
        RefreshDoctorLists();
        _lstDoctors.SelectedItem = doc;
    }

    private void DeleteSelectedDoctor()
    {
        if (SelectedDoctor is not { } doc) return;
        _generator.Doctors.Remove(doc);
        RefreshDoctorLists();
    }

    private void RefreshSelectedDoctorEditor()
    {
        _updatingUi = true;
        var doc = SelectedDoctor;
        _txtDocName.Text = doc?.Name ?? "";
        _txtDocEmail.Text = doc?.Email ?? "";

        _chkDocCerts.Items.Clear();
        foreach (var cert in _certifications)
            _chkDocCerts.Items.Add(cert, doc != null && doc.Certifications.Contains(cert));

        _updatingUi = false;
        RefreshSelectedDoctorAvailability();
    }

    private void UpdateSelectedDoctorName()
    {
        if (_updatingUi || SelectedDoctor is not { } doc) return;
        doc.Name = _txtDocName.Text;
        int idx = _lstDoctors.SelectedIndex;
        if (idx >= 0) _lstDoctors.Items[idx] = doc;
    }

    private void OnDoctorCertToggled(ItemCheckEventArgs e)
    {
        if (_updatingUi || SelectedDoctor is not { } doc) return;
        var cert = (Certification)_chkDocCerts.Items[e.Index];
        if (e.NewValue == CheckState.Checked) doc.Certifications.Add(cert);
        else doc.Certifications.Remove(cert);
    }

    private void RefreshSelectedDoctorAvailability()
    {
        _updatingUi = true;
        _gridAvail.Rows.Clear();
        if (SelectedDoctor is { } doc)
        {
            for (int d = 0; d < _generator.DayCount && d < doc.Availability.Count; d++)
            {
                var dayAvail = doc.Availability[d][0];
                var nightAvail = doc.Availability[d][1];
                _gridAvail.Rows.Add(
                    $"{d + 1}. {CzechWeekday(GetWeekday(d))}",
                    dayAvail != ShiftAvailability.Unavailable,
                    dayAvail == ShiftAvailability.Preferred,
                    nightAvail != ShiftAvailability.Unavailable,
                    nightAvail == ShiftAvailability.Preferred);
            }
        }
        _updatingUi = false;
    }

    private void OnAvailabilityCellChanged(DataGridViewCellEventArgs e)
    {
        if (_updatingUi || SelectedDoctor is not { } doc || e.RowIndex < 0 || e.ColumnIndex < 1) return;

        var row = _gridAvail.Rows[e.RowIndex];
        bool day = Convert.ToBoolean(row.Cells[1].Value);
        bool dayPref = Convert.ToBoolean(row.Cells[2].Value);
        bool night = Convert.ToBoolean(row.Cells[3].Value);
        bool nightPref = Convert.ToBoolean(row.Cells[4].Value);

        // Keep availability and preference consistent
        if (e.ColumnIndex == 2 && dayPref) day = true;
        if (e.ColumnIndex == 1 && !day) dayPref = false;
        if (e.ColumnIndex == 4 && nightPref) night = true;
        if (e.ColumnIndex == 3 && !night) nightPref = false;

        _updatingUi = true;
        row.Cells[1].Value = day;
        row.Cells[2].Value = dayPref;
        row.Cells[3].Value = night;
        row.Cells[4].Value = nightPref;
        _updatingUi = false;

        var dayState = !day ? ShiftAvailability.Unavailable : (dayPref ? ShiftAvailability.Preferred : ShiftAvailability.Available);
        var nightState = !night ? ShiftAvailability.Unavailable : (nightPref ? ShiftAvailability.Preferred : ShiftAvailability.Available);
        doc.Availability[e.RowIndex] = new DayShifts(dayState, nightState);
    }

    private void SetSelectedDoctorAvailability(Func<int, DayShifts> rule)
    {
        if (SelectedDoctor is not { } doc) return;
        for (int d = 0; d < doc.Availability.Count; d++)
            doc.Availability[d] = rule(d);
        RefreshSelectedDoctorAvailability();
    }

    // --- Shift Requirements ---

    private void RefreshShiftsGrid()
    {
        _updatingUi = true;
        _gridShifts.Rows.Clear();
        for (int d = 0; d < _generator.DayRequirements.Count; d++)
        {
            var req = _generator.DayRequirements[d];
            string dayCerts = string.Join(", ", req.DayShift.RequiredCertifications.Select(kv => $"{kv.Key.Name}: {kv.Value}"));
            string nightCerts = string.Join(", ", req.NightShift.RequiredCertifications.Select(kv => $"{kv.Key.Name}: {kv.Value}"));
            _gridShifts.Rows.Add($"{d + 1}. {CzechWeekday(GetWeekday(d))}", req.DayShift.TotalDoctors, req.NightShift.TotalDoctors, dayCerts, nightCerts);
        }
        _updatingUi = false;
    }

    private void OnShiftGridEdited(DataGridViewCellEventArgs e)
    {
        if (_updatingUi || e.RowIndex < 0 || e.ColumnIndex is not (1 or 2)) return;
        if (int.TryParse(_gridShifts.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString(), out int val) && val >= 0)
        {
            if (e.ColumnIndex == 1) _generator.DayRequirements[e.RowIndex].DayShift.TotalDoctors = val;
            else _generator.DayRequirements[e.RowIndex].NightShift.TotalDoctors = val;
        }
        RefreshShiftsGrid();
    }

    private void ApplyBulkHeadcount(Func<int, bool> dayFilter)
    {
        for (int d = 0; d < _generator.DayRequirements.Count; d++)
        {
            if (!dayFilter(d)) continue;
            _generator.DayRequirements[d].DayShift.TotalDoctors = (int)_numBulkDay.Value;
            _generator.DayRequirements[d].NightShift.TotalDoctors = (int)_numBulkNight.Value;
        }
        RefreshShiftsGrid();
    }

    private void ApplyCertRequirement(bool allDays)
    {
        if (_cmbBulkCert.SelectedItem is not Certification cert) return;
        int count = (int)_numBulkCertCount.Value;
        int shiftMode = _cmbBulkCertShift.SelectedIndex; // 0 = Both, 1 = Day, 2 = Night
        int selectedDay = _gridShifts.CurrentCell?.RowIndex ?? -1;

        for (int d = 0; d < _generator.DayRequirements.Count; d++)
        {
            if (!allDays && d != selectedDay) continue;
            if (shiftMode is 0 or 1) SetCert(_generator.DayRequirements[d].DayShift, cert, count);
            if (shiftMode is 0 or 2) SetCert(_generator.DayRequirements[d].NightShift, cert, count);
        }
        RefreshShiftsGrid();
    }

    private static void SetCert(ShiftRequirement req, Certification cert, int count)
    {
        if (count <= 0) req.RequiredCertifications.Remove(cert);
        else req.RequiredCertifications[cert] = count;
    }

    private void ClearCertRequirements()
    {
        int shiftMode = _cmbBulkCertShift.SelectedIndex;
        foreach (var req in _generator.DayRequirements)
        {
            if (shiftMode is 0 or 1) req.DayShift.RequiredCertifications.Clear();
            if (shiftMode is 0 or 2) req.NightShift.RequiredCertifications.Clear();
        }
        RefreshShiftsGrid();
    }

    // --- Rules ---

    private void UpdateModeInputStates()
    {
        var mode = (_cmbMode.SelectedItem as Choice<RunMode>)?.Value ?? RunMode.Unlimited;
        _numLimit.Enabled = mode == RunMode.Limit;
        _numTimeout.Enabled = mode == RunMode.Timeout;
    }

    private void UpdateRuleInputStates()
    {
        string type = (_cmbRuleType.SelectedItem as Choice<string>)?.Value ?? "";
        _cmbRuleDoctorB.Enabled = type == "CannotWorkTogether";
        _chkRulePartners.Enabled = type == "MustWorkWithAny";
        _numRuleValue.Enabled = type is "MaxConsecutiveWorkDays" or "MaxShifts" or "MinShifts";
        _numRuleStartDay.Enabled = type is "MaxShifts" or "MinShifts";
        _numRuleEndDay.Enabled = type is "MaxShifts" or "MinShifts";
        _cmbRuleShift.Enabled = type is "MaxShifts" or "MinShifts";
        _cmbRuleDaysMode.Enabled = type == "CannotWorkTogether";
    }

    private void RefreshRulesList(int selectIndex = -1)
    {
        _lstRules.Items.Clear();
        foreach (var rule in _generator.Rules)
            _lstRules.Items.Add(DescribeRule(rule));

        if (selectIndex >= 0 && selectIndex < _lstRules.Items.Count)
            _lstRules.SelectedIndex = selectIndex;
        else
            LoadSelectedRuleIntoEditor();
    }

    private void LoadSelectedRuleIntoEditor()
    {
        int idx = _lstRules.SelectedIndex;
        bool hasSelection = idx >= 0 && idx < _generator.Rules.Count;
        _btnSaveRule.Enabled = hasSelection;
        _btnDeleteRule.Enabled = hasSelection;
        if (!hasSelection) return;

        var rule = _generator.Rules[idx];
        switch (rule)
        {
            case MaxOneShiftPerDayRule r:
                SelectChoice(_cmbRuleType, "MaxOneShiftPerDay");
                SelectRuleDoctor(_cmbRuleDoctor, r.DoctorId);
                break;
            case NoDayAfterNightRule r:
                SelectChoice(_cmbRuleType, "NoDayAfterNight");
                SelectRuleDoctor(_cmbRuleDoctor, r.DoctorId);
                break;
            case NoConsecutiveNightsRule r:
                SelectChoice(_cmbRuleType, "NoConsecutiveNights");
                SelectRuleDoctor(_cmbRuleDoctor, r.DoctorId);
                break;
            case MaxConsecutiveWorkDaysRule r:
                SelectChoice(_cmbRuleType, "MaxConsecutiveWorkDays");
                SelectRuleDoctor(_cmbRuleDoctor, r.DoctorId);
                _numRuleValue.Value = Math.Clamp(r.MaxDays, 1, 100);
                break;
            case MaxShiftsRule r:
                SelectChoice(_cmbRuleType, "MaxShifts");
                SelectRuleDoctor(_cmbRuleDoctor, r.DoctorId);
                _numRuleValue.Value = Math.Clamp(r.MaxShifts, 1, 100);
                _numRuleStartDay.Value = Math.Clamp(r.StartDay + 1, 1, 60);
                _numRuleEndDay.Value = Math.Clamp(r.EndDay + 1, 1, 60);
                _cmbRuleShift.SelectedIndex = r.ShiftFilter switch { ShiftType.Day => 1, ShiftType.Night => 2, _ => 0 };
                break;
            case MinShiftsRule r:
                SelectChoice(_cmbRuleType, "MinShifts");
                SelectRuleDoctor(_cmbRuleDoctor, r.DoctorId);
                _numRuleValue.Value = Math.Clamp(r.MinShifts, 1, 100);
                _numRuleStartDay.Value = Math.Clamp(r.StartDay + 1, 1, 60);
                _numRuleEndDay.Value = Math.Clamp(r.EndDay + 1, 1, 60);
                _cmbRuleShift.SelectedIndex = r.ShiftFilter switch { ShiftType.Day => 1, ShiftType.Night => 2, _ => 0 };
                break;
            case MustWorkWithAnyRule r:
                SelectChoice(_cmbRuleType, "MustWorkWithAny");
                SelectRuleDoctor(_cmbRuleDoctor, r.DoctorId);
                for (int i = 0; i < _chkRulePartners.Items.Count; i++)
                    _chkRulePartners.SetItemChecked(i, _chkRulePartners.Items[i] is Doctor d && r.AllowedPartnerIds.Contains(d.Id));
                break;
            case CannotWorkTogetherRule r:
                SelectChoice(_cmbRuleType, "CannotWorkTogether");
                SelectRuleDoctor(_cmbRuleDoctor, r.DoctorIdA);
                SelectRuleDoctor(_cmbRuleDoctorB, r.DoctorIdB);
                _cmbRuleDaysMode.SelectedIndex = r.ActiveDays == null ? 0
                    : r.ActiveDays.All(d => !IsWeekend(d)) ? 1 : 2;
                break;
        }
        UpdateRuleInputStates();
    }

    private static void SelectRuleDoctor(ComboBox combo, int? doctorId)
    {
        if (doctorId == null)
        {
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
            return;
        }
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is Doctor d && d.Id == doctorId.Value)
            {
                combo.SelectedIndex = i;
                return;
            }
        }
    }

    private Rule? BuildRuleFromUi()
    {
        string type = (_cmbRuleType.SelectedItem as Choice<string>)?.Value ?? "";
        int? docId = _cmbRuleDoctor.SelectedItem is Doctor d1 ? d1.Id : null;
        int value = (int)_numRuleValue.Value;
        int startDay = (int)_numRuleStartDay.Value - 1;
        int endDay = (int)_numRuleEndDay.Value - 1;
        ShiftType? shiftFilter = _cmbRuleShift.SelectedIndex switch { 1 => ShiftType.Day, 2 => ShiftType.Night, _ => null };

        return type switch
        {
            "MaxOneShiftPerDay" => new MaxOneShiftPerDayRule(docId),
            "NoDayAfterNight" => new NoDayAfterNightRule(docId),
            "NoConsecutiveNights" => new NoConsecutiveNightsRule(docId),
            "MaxConsecutiveWorkDays" => new MaxConsecutiveWorkDaysRule(value, docId),
            "MaxShifts" when docId.HasValue => new MaxShiftsRule(docId.Value, value, startDay, endDay, shiftFilter),
            "MinShifts" when docId.HasValue => new MinShiftsRule(docId.Value, value, startDay, endDay, shiftFilter),
            "MustWorkWithAny" when docId.HasValue => new MustWorkWithAnyRule(docId.Value, _chkRulePartners.CheckedItems.Cast<Doctor>().Select(d => d.Id)),
            "CannotWorkTogether" when docId.HasValue && _cmbRuleDoctorB.SelectedItem is Doctor d2 =>
                new CannotWorkTogetherRule(docId.Value, d2.Id, GetSelectedActiveDays()),
            _ => null
        };
    }

    private void AddRuleFromUi()
    {
        var rule = BuildRuleFromUi();
        if (rule == null)
        {
            MessageBox.Show("Pro toto pravidlo vyberte konkrétního lékaře.", "Pravidlo");
            return;
        }
        _generator.Rules.Add(rule);
        RefreshRulesList(_generator.Rules.Count - 1);
    }

    private void SaveSelectedRuleFromUi()
    {
        int idx = _lstRules.SelectedIndex;
        if (idx < 0 || idx >= _generator.Rules.Count) return;

        var rule = BuildRuleFromUi();
        if (rule == null)
        {
            MessageBox.Show("Pro toto pravidlo vyberte konkrétního lékaře.", "Pravidlo");
            return;
        }
        _generator.Rules[idx] = rule;
        RefreshRulesList(idx);
    }

    private List<int>? GetSelectedActiveDays() => _cmbRuleDaysMode.SelectedIndex switch
    {
        1 => Enumerable.Range(0, _generator.DayCount).Where(d => !IsWeekend(d)).ToList(),
        2 => Enumerable.Range(0, _generator.DayCount).Where(IsWeekend).ToList(),
        _ => null
    };

    private void DeleteSelectedRule()
    {
        if (_lstRules.SelectedIndex < 0) return;
        _generator.Rules.RemoveAt(_lstRules.SelectedIndex);
        RefreshRulesList();
    }

    private string DescribeRule(Rule rule)
    {
        string DocName(int? id) => id == null
            ? "Všichni"
            : _generator.Doctors.FirstOrDefault(d => d.Id == id)?.Name ?? $"ID {id}";

        return rule switch
        {
            MaxOneShiftPerDayRule r => $"Max 1 služba denně ({DocName(r.DoctorId)})",
            NoDayAfterNightRule r => $"Bez denní po noční ({DocName(r.DoctorId)})",
            NoConsecutiveNightsRule r => $"Bez dvou nočních po sobě ({DocName(r.DoctorId)})",
            MaxConsecutiveWorkDaysRule r => $"Max {r.MaxDays} dnů v řadě ({DocName(r.DoctorId)})",
            MaxShiftsRule r => $"{DocName(r.DoctorId)}: max {r.MaxShifts} služeb (dny {r.StartDay + 1}–{r.EndDay + 1}, {CzechShiftFilter(r.ShiftFilter)})",
            MinShiftsRule r => $"{DocName(r.DoctorId)}: min {r.MinShifts} služeb (dny {r.StartDay + 1}–{r.EndDay + 1}, {CzechShiftFilter(r.ShiftFilter)})",
            MustWorkWithAnyRule r => $"{DocName(r.DoctorId)} jen s [{string.Join(", ", r.AllowedPartnerIds.Select(id => DocName(id)))}]",
            CannotWorkTogetherRule r => $"{DocName(r.DoctorIdA)} a {DocName(r.DoctorIdB)} nesmí spolu" + (r.ActiveDays != null ? $" ({r.ActiveDays.Count} dnů)" : ""),
            _ => rule.GetType().Name
        };
    }

    // --- Results & File Dialogs ---

    private void RefreshResultsView()
    {
        var sols = _generator.GetStoredSolutions();
        _lblResultsInfo.Text = $"Celkem nalezeno: {_generator.GetStatus().TotalSolutionsFound:N0} (uloženo: {sols.Count})";
        _numSolutionIndex.Maximum = Math.Max(1, sols.Count);
        ShowSelectedSolution();
    }

    private void ShowSelectedSolution()
    {
        var sols = _generator.GetStoredSolutions();
        int idx = (int)_numSolutionIndex.Value - 1;
        if (idx < 0 || idx >= sols.Count)
        {
            _displayedSchedule = null;
            _txtScheduleOutput.Text = "Zatím není uloženo žádné řešení.";
            return;
        }
        _displayedSchedule = sols[idx];
        _txtScheduleOutput.Text = ScheduleFormatter.FormatTable(_displayedSchedule, _generator.Doctors);
    }

    private void ShowBestSolution()
    {
        _displayedSchedule = _generator.GetBestSolution();
        _txtScheduleOutput.Text = _displayedSchedule == null
            ? "Zatím nebylo nalezeno žádné řešení."
            : ScheduleFormatter.FormatTable(_displayedSchedule, _generator.Doctors);
    }

    private void SaveEmailSettings()
    {
        _settings.SenderEmail = _txtSenderEmail.Text.Trim();
        _settings.EmailApiKey = _txtApiKey.Text.Trim();
        _settings.Save();
        MessageBox.Show("Nastavení e-mailu bylo uloženo do settings.json.", "E-mail");
    }

    private async Task SendScheduleEmailsAsync(Button triggerButton)
    {
        var schedule = _displayedSchedule ?? _generator.GetBestSolution();
        if (schedule == null)
        {
            MessageBox.Show("Není žádný rozpis k odeslání.", "Odeslat e-mailem");
            return;
        }

        _settings.SenderEmail = _txtSenderEmail.Text.Trim();
        _settings.EmailApiKey = _txtApiKey.Text.Trim();

        triggerButton.Enabled = false;
        try
        {
            var summary = await EmailSender.SendSchedulesAsync(schedule, _generator.Doctors, _settings);
            string msg = $"Odesláno e-mailů: {summary.SentCount}\nPřeskočeno (bez e-mailu): {summary.SkippedWithoutEmail}";
            if (summary.Errors.Count > 0)
                msg += "\n\nChyby:\n" + string.Join("\n", summary.Errors);

            MessageBox.Show(msg, "Odeslání rozpisu", MessageBoxButtons.OK,
                summary.Errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Chyba odesílání", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            triggerButton.Enabled = true;
        }
    }

    private void LoadJsonDialog()
    {
        using var dlg = new OpenFileDialog { Filter = "JSON soubory (*.json)|*.json", InitialDirectory = GetScenariosDirectory() };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            _generator.Dispose();
            _generator = ConfigSerializer.LoadFromFile(dlg.FileName);
            LoadGeneratorIntoUi(_generator);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Chyba načítání", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveJsonDialog()
    {
        using var dlg = new SaveFileDialog { Filter = "JSON soubory (*.json)|*.json", FileName = "scenar.json", InitialDirectory = GetScenariosDirectory() };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        ConfigSerializer.SaveToFile(_generator, dlg.FileName);
    }

    private static string GetScenariosDirectory()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "scenarios");
        return Directory.Exists(local) ? local : AppContext.BaseDirectory;
    }

    private void ExportCsvDialog()
    {
        var best = _generator.GetBestSolution();
        if (best == null)
        {
            MessageBox.Show("Není co exportovat (nebylo nalezeno žádné řešení).", "Export");
            return;
        }
        using var dlg = new SaveFileDialog { Filter = "CSV soubory (*.csv)|*.csv", FileName = "rozpis.csv" };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        ScheduleFormatter.ExportCsv(best, dlg.FileName);
    }

    // --- Small helpers ---

    private Weekday GetWeekday(int day) => (Weekday)(((int)_generator.StartWeekday + day) % 7);
    private bool IsWeekend(int day) => GetWeekday(day) is Weekday.Saturday or Weekday.Sunday;

    private static Button MakeQuickButton(string text, EventHandler onClick)
    {
        var btn = new Button { Text = text, AutoSize = true };
        btn.Click += onClick;
        return btn;
    }

    private static void SelectChoice<T>(ComboBox combo, T value)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is Choice<T> c && EqualityComparer<T>.Default.Equals(c.Value, value))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
    }

    private static string CzechWeekday(Weekday wd) => wd switch
    {
        Weekday.Monday => "Pondělí",
        Weekday.Tuesday => "Úterý",
        Weekday.Wednesday => "Středa",
        Weekday.Thursday => "Čtvrtek",
        Weekday.Friday => "Pátek",
        Weekday.Saturday => "Sobota",
        Weekday.Sunday => "Neděle",
        _ => wd.ToString()
    };

    private static string CzechRunMode(RunMode mode) => mode switch
    {
        RunMode.Unlimited => "Bez omezení",
        RunMode.Limit => "Omezení počtu řešení",
        RunMode.Timeout => "Časový limit",
        _ => mode.ToString()
    };

    private static string CzechEngineState(EngineState state) => state switch
    {
        EngineState.Idle => "Připraveno",
        EngineState.Running => "Běží",
        EngineState.Paused => "Pozastaveno",
        EngineState.Completed => "Dokončeno",
        EngineState.Stopped => "Zastaveno",
        EngineState.Faulted => "Chyba",
        _ => state.ToString()
    };

    private static string CzechWorkerState(WorkerState state) => state switch
    {
        WorkerState.Idle => "Čeká",
        WorkerState.Running => "Pracuje",
        WorkerState.Paused => "Pozastaveno",
        WorkerState.Finished => "Hotovo",
        WorkerState.Stopped => "Zastaveno",
        WorkerState.Faulted => "Chyba",
        _ => state.ToString()
    };

    private static string CzechShiftFilter(ShiftType? shift) => shift switch
    {
        ShiftType.Day => "denní",
        ShiftType.Night => "noční",
        _ => "všechny"
    };

    private sealed record Choice<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }
}
