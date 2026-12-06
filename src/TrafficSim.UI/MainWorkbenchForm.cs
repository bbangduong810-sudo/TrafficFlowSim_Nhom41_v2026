using TrafficSim.Core.Common;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Engine;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;
using TrafficSim.IO;
using TrafficSim.UI.Controllers;
using TrafficSim.UI.Views;

namespace TrafficSim.UI;

/// <summary>
/// 3-Zone Scientific Workbench Form (MI4090 Standard Layout):
/// - Top Toolbar: UC01 Preset Loader, UC03 Start/Pause/Speed, UC04 Step, UC05 Reset &amp; Benchmark, UC06 Export CSV/PNG.
/// - Left Panel: Mathematical &amp; Traffic Parameters with explicit SI units &amp; Runtime Policy/Integrator Selector.
/// - Center Split: Left = 2D Intersection Animation (GDI+); Right-Top = Scientific KPI Charts; Right-Bottom = Step Data Table &amp; Benchmark Table.
/// </summary>
public sealed class MainWorkbenchForm : Form, ISimulationObserver
{
    private readonly WorkbenchController _controller;
    private readonly System.Windows.Forms.Timer _simTimer;

    private ComboBox _cboPresets = null!;
    private ComboBox _cboPolicy = null!;
    private ComboBox _cboIntegrator = null!;
    private NumericUpDown _nudDt = null!;
    private NumericUpDown _nudSeed = null!;
    private NumericUpDown _nudMaxSteps = null!;
    private NumericUpDown _nudNorthFlow = null!;
    private NumericUpDown _nudSouthFlow = null!;
    private NumericUpDown _nudEastFlow = null!;
    private NumericUpDown _nudWestFlow = null!;
    private NumericUpDown _nudNsGreen = null!;
    private NumericUpDown _nudEwGreen = null!;

    private Button _btnStartPause = null!;
    private Button _btnStep = null!;
    private Button _btnReset = null!;
    private Button _btnApplyParams = null!;
    private Button _btnExport = null!;
    private Button _btnBenchmark = null!;
    private TrackBar _trkSpeed = null!;
    private Label _lblSpeedVal = null!;
    private Label _lblStatusText = null!;
    private Label _lblKpiSummary = null!;

    private IntersectionCanvasPanel _canvasPanel = null!;
    private ScientificChartPanel _chartPanel = null!;
    private DataGridView _gridSteps = null!;
    private DataGridView _gridBenchmark = null!;
    private TabControl _bottomTabs = null!;
    private SplitContainer _mainSplit = null!;
    private SplitContainer _rightSplit = null!;

    private readonly List<(string FileName, string FullPath)> _presetEntries = new();
    private bool _isRunning;
    private int _stepsPerTimerTick = 1;
    private bool _suppressPolicyEvent;

    public IntersectionCanvasPanel CanvasView => _canvasPanel;
    public ScientificChartPanel ChartView => _chartPanel;

    public MainWorkbenchForm(WorkbenchController controller)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));

        Text = "SciTraffic Workbench v2026 — Mô phỏng Dòng chảy Giao thông Đô thị & Điều khiển Đèn Tín hiệu (Nhóm 41 - MI4090)";
        MinimumSize = new Size(1220, 760);
        Size = new Size(1420, 860);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);
        BackColor = Color.FromArgb(242, 245, 249);

        BuildWorkbenchLayout();

        _simTimer = new System.Windows.Forms.Timer
        {
            Interval = Math.Max(20, _controller.AppSettings.DefaultUiRefreshIntervalMs)
        };
        _simTimer.Tick += OnSimulationTimerTick;

        // Subscribe observers cleanly (Observer Pattern)
        _controller.Runner.Subscribe(_canvasPanel);
        _controller.Runner.Subscribe(_chartPanel);
        _controller.Runner.Subscribe(this);

        LoadPresetList();
        SyncInputsFromConfig(_controller.Runner.Config);

        StepMetricsSnapshot initial = _controller.Runner.History[^1];
        _canvasPanel.BindInitialState(_controller.Runner.Intersection, initial);
        _chartPanel.LoadSeries(_controller.Runner.History);
        AppendStepRow(initial);
        UpdateStatusBar(initial, "Sẵn sàng vận hành mô phỏng.");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _simTimer.Stop();
            _simTimer.Dispose();
            _controller.Runner.Unsubscribe(_canvasPanel);
            _controller.Runner.Unsubscribe(_chartPanel);
            _controller.Runner.Unsubscribe(this);
        }
        base.Dispose(disposing);
    }

    public void PopulateBenchmarkGrid(IReadOnlyList<BenchmarkRecord> records)
    {
        _gridBenchmark.Rows.Clear();
        foreach (BenchmarkRecord r in records)
        {
            _gridBenchmark.Rows.Add(
                r.PolicyDisplayName,
                r.TargetVehicleCountN,
                r.ExecutedSteps,
                $"{r.ElapsedMilliseconds:F2}",
                $"{r.AverageWaitSeconds:F2}",
                $"{r.ThroughputVehPerMin:F2}",
                $"{r.MeanSpeedMps:F2}",
                r.DischargedVehicles);
        }
        _bottomTabs.SelectedIndex = 1;
    }

    public void OnStepCompleted(Intersection intersection, StepMetricsSnapshot snapshot)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => OnStepCompleted(intersection, snapshot));
            return;
        }

        // Record every 5th step during fast playback or every step during single-step mode
        if (!_isRunning || snapshot.StepIndex % 5 == 0)
        {
            AppendStepRow(snapshot);
        }

        UpdateStatusBar(snapshot, _isRunning ? "Đang chạy mô phỏng thời gian thực..." : "Đã thực hiện bước đơn (Step).");

        if (_controller.Runner.IsCompleted && _isRunning)
        {
            SetRunningState(false);
            UpdateStatusBar(snapshot, $"Hoàn thành {snapshot.StepIndex} bước mô phỏng.");
        }
    }

    public void OnSimulationReset(Intersection intersection, StepMetricsSnapshot initialSnapshot)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => OnSimulationReset(intersection, initialSnapshot));
            return;
        }

        _gridSteps.Rows.Clear();
        AppendStepRow(initialSnapshot);
        UpdateStatusBar(initialSnapshot, $"Đã đặt lại bài toán (Seed = {_controller.Runner.Config.RandomSeed}).");
    }

    public void OnSimulationError(TrafficSimulationException error)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => OnSimulationError(error));
            return;
        }

        SetRunningState(false);
        MessageBox.Show(
            this,
            $"Mã lỗi: {error.ErrorCode}\nChi tiết: {error.Message}",
            "Cảnh báo An toàn Số học / Ràng buộc Miền",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
    }

    private void BuildWorkbenchLayout()
    {
        // 1. Top Control Bar
        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 52,
            BackColor = Color.FromArgb(17, 32, 54),
            Padding = new Padding(10, 8, 10, 8)
        };

        var lblPreset = new Label
        {
            Text = "Kịch bản Preset:",
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(12, 16),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold)
        };

        _cboPresets = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(118, 12),
            Width = 245
        };
        _cboPresets.SelectedIndexChanged += OnPresetSelected;

        _btnStartPause = CreateToolbarButton("▶ Chạy (Start)", new Point(374, 10), 118, Color.FromArgb(22, 163, 74));
        _btnStartPause.Click += (_, _) => SetRunningState(!_isRunning);

        _btnStep = CreateToolbarButton("⏭ Bước đơn (Step)", new Point(498, 10), 132, Color.FromArgb(37, 99, 235));
        _btnStep.Click += OnStepClicked;

        _btnReset = CreateToolbarButton("↺ Đặt lại (Reset)", new Point(636, 10), 120, Color.FromArgb(100, 116, 139));
        _btnReset.Click += (_, _) =>
        {
            SetRunningState(false);
            _controller.ResetSimulation();
        };

        var lblSpeed = new Label
        {
            Text = "Tốc độ:",
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(768, 16)
        };

        _trkSpeed = new TrackBar
        {
            Minimum = 1,
            Maximum = 10,
            Value = 2,
            TickStyle = TickStyle.None,
            AutoSize = false,
            Size = new Size(96, 28),
            Location = new Point(820, 12)
        };
        _trkSpeed.ValueChanged += (_, _) =>
        {
            _stepsPerTimerTick = _trkSpeed.Value;
            _lblSpeedVal.Text = $"{_stepsPerTimerTick}x";
        };

        _lblSpeedVal = new Label
        {
            Text = "2x",
            ForeColor = Color.Gold,
            AutoSize = true,
            Location = new Point(920, 16),
            Font = new Font("Consolas", 9.5f, FontStyle.Bold)
        };
        _stepsPerTimerTick = 2;

        _btnExport = CreateToolbarButton("💾 Xuất CSV & PNG", new Point(962, 10), 138, Color.FromArgb(13, 148, 136));
        _btnExport.Click += OnExportClicked;

        _btnBenchmark = CreateToolbarButton("⚡ Benchmark N", new Point(1106, 10), 130, Color.FromArgb(194, 65, 12));
        _btnBenchmark.Click += OnBenchmarkClicked;

        topBar.Controls.AddRange([
            lblPreset, _cboPresets, _btnStartPause, _btnStep, _btnReset,
            lblSpeed, _trkSpeed, _lblSpeedVal, _btnExport, _btnBenchmark
        ]);

        // 2. Bottom Status Strip
        var statusPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 30,
            BackColor = Color.FromArgb(24, 38, 60),
            Padding = new Padding(12, 5, 12, 5)
        };

        _lblStatusText = new Label
        {
            Dock = DockStyle.Left,
            Width = 560,
            ForeColor = Color.LightCyan,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.8f)
        };

        _lblKpiSummary = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Color.Khaki,
            TextAlign = ContentAlignment.MiddleRight,
            Font = new Font("Consolas", 8.8f, FontStyle.Bold)
        };
        statusPanel.Controls.Add(_lblKpiSummary);
        statusPanel.Controls.Add(_lblStatusText);

        // 3. Left Configuration Sidebar (295 px)
        var leftSidebar = BuildLeftParameterSidebar();

        // 4. Main Center-Right Workspace Split
        _mainSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6,
            BackColor = Color.FromArgb(215, 222, 232)
        };

        _canvasPanel = new IntersectionCanvasPanel { Dock = DockStyle.Fill };
        _mainSplit.Panel1.Padding = new Padding(6);
        _mainSplit.Panel1.Controls.Add(_canvasPanel);

        _rightSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 6,
            BackColor = Color.FromArgb(215, 222, 232)
        };

        _chartPanel = new ScientificChartPanel { Dock = DockStyle.Fill };
        _rightSplit.Panel1.Padding = new Padding(4);
        _rightSplit.Panel1.Controls.Add(_chartPanel);

        _bottomTabs = BuildBottomDataTabs();
        _rightSplit.Panel2.Padding = new Padding(4);
        _rightSplit.Panel2.Controls.Add(_bottomTabs);

        _mainSplit.Panel2.Controls.Add(_rightSplit);

        Controls.Add(_mainSplit);
        Controls.Add(leftSidebar);
        Controls.Add(statusPanel);
        Controls.Add(topBar);

        Shown += (_, _) => ApplyBalancedSplitProportions();
        Resize += (_, _) => ApplyBalancedSplitProportions();
    }

    public void ApplyBalancedSplitProportions()
    {
        if (_mainSplit.Width > 300)
        {
            _mainSplit.SplitterDistance = (int)(_mainSplit.Width * 0.48);
        }
        if (_rightSplit.Height > 240)
        {
            _rightSplit.SplitterDistance = (int)(_rightSplit.Height * 0.62);
        }
    }

    private Panel BuildLeftParameterSidebar()
    {
        var sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 286,
            BackColor = Color.White,
            Padding = new Padding(10),
            AutoScroll = true
        };

        int y = 8;
        AddSectionHeader(sidebar, "1. THUẬT TOÁN & BỘ TÍCH PHÂN", ref y);

        AddFieldLabel(sidebar, "Chính sách đèn (Strategy Runtime):", ref y);
        _cboPolicy = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(12, y),
            Width = 254
        };
        _cboPolicy.Items.AddRange(["FIXED", "WEBSTER", "MAX_PRESSURE"]);
        _cboPolicy.SelectedIndexChanged += OnRuntimePolicyChanged;
        sidebar.Controls.Add(_cboPolicy);
        y += 30;

        AddFieldLabel(sidebar, "Bộ giải ODE động học IDM:", ref y);
        _cboIntegrator = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(12, y),
            Width = 254
        };
        _cboIntegrator.Items.AddRange(["HeunRk2", "ExplicitEuler"]);
        sidebar.Controls.Add(_cboIntegrator);
        y += 32;

        AddSectionHeader(sidebar, "2. THAM SỐ SỐ HỌC & TÁI LẬP SEED", ref y);
        _nudDt = AddNumericRow(sidebar, "Bước thời gian Δt (s):", 0.01m, 2.00m, 0.05m, 2, 0.20m, ref y);
        _nudMaxSteps = AddNumericRow(sidebar, "Số bước tối đa N_max:", 100m, 20000m, 100m, 0, 1800m, ref y);
        _nudSeed = AddNumericRow(sidebar, "Random Seed cố định:", 1m, 9999999m, 1m, 0, 202641m, ref y);
        y += 4;

        AddSectionHeader(sidebar, "3. LƯU LƯỢNG ĐẾN λ (xe/giờ)", ref y);
        _nudNorthFlow = AddNumericRow(sidebar, "Hướng Bắc λ_N (xe/h):", 0m, 3000m, 40m, 0, 780m, ref y);
        _nudSouthFlow = AddNumericRow(sidebar, "Hướng Nam λ_S (xe/h):", 0m, 3000m, 40m, 0, 740m, ref y);
        _nudEastFlow = AddNumericRow(sidebar, "Hướng Đông λ_E (xe/h):", 0m, 3000m, 40m, 0, 260m, ref y);
        _nudWestFlow = AddNumericRow(sidebar, "Hướng Tây λ_W (xe/h):", 0m, 3000m, 40m, 0, 240m, ref y);
        y += 4;

        AddSectionHeader(sidebar, "4. CHU KỲ ĐÈN CƠ SỞ (giây [s])", ref y);
        _nudNsGreen = AddNumericRow(sidebar, "Xanh Bắc-Nam G_NS (s):", 4m, 120m, 2m, 1, 24m, ref y);
        _nudEwGreen = AddNumericRow(sidebar, "Xanh Đông-Tây G_EW (s):", 4m, 120m, 2m, 1, 22m, ref y);
        y += 8;

        _btnApplyParams = new Button
        {
            Text = "✔ Áp dụng Cấu hình & Khởi tạo lại",
            Location = new Point(12, y),
            Size = new Size(254, 34),
            BackColor = Color.FromArgb(30, 64, 175),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold)
        };
        _btnApplyParams.FlatAppearance.BorderSize = 0;
        _btnApplyParams.Click += OnApplyConfigurationClicked;
        sidebar.Controls.Add(_btnApplyParams);
        y += 42;

        // Mathematical equation quick-reference card
        var lblFormula = new Label
        {
            Location = new Point(12, y),
            Size = new Size(254, 96),
            BackColor = Color.FromArgb(245, 248, 255),
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(6),
            Font = new Font("Consolas", 7.6f),
            Text = "Mô hình Toán học Lõi:\n"
                 + "• IDM: a = a_max[1-(v/v0)^4-(s*/s)^2]\n"
                 + "• Webster: C* = (1.5L + 5) / (1 - Y)\n"
                 + "• MaxPressure: P = Σ PCU·(1 + β·w_i)\n"
                 + "• Bất biến: NS_Light ⊥ EW_Light"
        };
        sidebar.Controls.Add(lblFormula);

        return sidebar;
    }

    private TabControl BuildBottomDataTabs()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };

        var tabSteps = new TabPage("Bảng Số liệu Bước (Step History ↔ CSV)");
        _gridSteps = CreateStyledGrid();
        _gridSteps.Columns.Add("Step", "Bước k");
        _gridSteps.Columns.Add("Time", "t (s)");
        _gridSteps.Columns.Add("Phase", "Pha đèn");
        _gridSteps.Columns.Add("NSQ", "HĐ Bắc-Nam (xe)");
        _gridSteps.Columns.Add("EWQ", "HĐ Đông-Tây (xe)");
        _gridSteps.Columns.Add("Active", "Đang chạy");
        _gridSteps.Columns.Add("Exited", "Đã thoát");
        _gridSteps.Columns.Add("Speed", "v̄ (m/s)");
        _gridSteps.Columns.Add("Wait", "W̄ chờ (s)");
        _gridSteps.Columns.Add("Throughput", "Thông lượng (xe/ph)");
        tabSteps.Controls.Add(_gridSteps);

        var tabBench = new TabPage("Thực nghiệm Benchmark Đa cỡ N (Big-O & So sánh)");
        _gridBenchmark = CreateStyledGrid();
        _gridBenchmark.Columns.Add("Policy", "Chính sách Điều phối");
        _gridBenchmark.Columns.Add("SizeN", "Cỡ tải N (xe)");
        _gridBenchmark.Columns.Add("Steps", "Số bước");
        _gridBenchmark.Columns.Add("TimeMs", "Thời gian chạy (ms)");
        _gridBenchmark.Columns.Add("WaitS", "Chờ TB W̄ (s)");
        _gridBenchmark.Columns.Add("Through", "Thông lượng (xe/ph)");
        _gridBenchmark.Columns.Add("Speed", "Vận tốc TB (m/s)");
        _gridBenchmark.Columns.Add("Exited", "Xe hoàn thành");
        tabBench.Controls.Add(_gridBenchmark);

        tabs.TabPages.Add(tabSteps);
        tabs.TabPages.Add(tabBench);
        return tabs;
    }

    private static DataGridView CreateStyledGrid()
    {
        return new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            Font = new Font("Consolas", 8.2f)
        };
    }

    private void LoadPresetList()
    {
        _presetEntries.Clear();
        _cboPresets.Items.Clear();

        string presetDir = AppPathResolver.GetPresetsDirectory();
        if (Directory.Exists(presetDir))
        {
            foreach (string path in Directory.GetFiles(presetDir, "*.json").OrderBy(p => p))
            {
                string fileName = Path.GetFileName(path);
                _presetEntries.Add((fileName, path));
                _cboPresets.Items.Add(fileName);
            }
        }

        if (_cboPresets.Items.Count > 0)
        {
            int idx = _presetEntries.FindIndex(p =>
                string.Equals(p.FileName, _controller.AppSettings.DefaultPresetFile, StringComparison.OrdinalIgnoreCase));
            _suppressPolicyEvent = true;
            _cboPresets.SelectedIndex = idx >= 0 ? idx : 0;
            _suppressPolicyEvent = false;
        }
    }

    private void SyncInputsFromConfig(SimulationConfig cfg)
    {
        _suppressPolicyEvent = true;
        int policyIdx = _cboPolicy.Items.IndexOf(cfg.PolicyCode.ToUpperInvariant());
        _cboPolicy.SelectedIndex = policyIdx >= 0 ? policyIdx : 0;

        int intIdx = _cboIntegrator.Items.IndexOf(cfg.IntegratorScheme.ToString());
        _cboIntegrator.SelectedIndex = intIdx >= 0 ? intIdx : 0;

        _nudDt.Value = Math.Clamp((decimal)cfg.TimeStepSeconds, _nudDt.Minimum, _nudDt.Maximum);
        _nudMaxSteps.Value = Math.Clamp(cfg.MaxSimulationSteps, _nudMaxSteps.Minimum, _nudMaxSteps.Maximum);
        _nudSeed.Value = Math.Clamp(cfg.RandomSeed, _nudSeed.Minimum, _nudSeed.Maximum);

        _nudNorthFlow.Value = Math.Clamp((decimal)cfg.NorthArrivalVehPerHour, _nudNorthFlow.Minimum, _nudNorthFlow.Maximum);
        _nudSouthFlow.Value = Math.Clamp((decimal)cfg.SouthArrivalVehPerHour, _nudSouthFlow.Minimum, _nudSouthFlow.Maximum);
        _nudEastFlow.Value = Math.Clamp((decimal)cfg.EastArrivalVehPerHour, _nudEastFlow.Minimum, _nudEastFlow.Maximum);
        _nudWestFlow.Value = Math.Clamp((decimal)cfg.WestArrivalVehPerHour, _nudWestFlow.Minimum, _nudWestFlow.Maximum);

        _nudNsGreen.Value = Math.Clamp((decimal)cfg.NorthSouthGreenSeconds, _nudNsGreen.Minimum, _nudNsGreen.Maximum);
        _nudEwGreen.Value = Math.Clamp((decimal)cfg.EastWestGreenSeconds, _nudEwGreen.Minimum, _nudEwGreen.Maximum);
        _suppressPolicyEvent = false;
    }

    private void OnPresetSelected(object? sender, EventArgs e)
    {
        if (_suppressPolicyEvent || _cboPresets.SelectedIndex < 0 || _cboPresets.SelectedIndex >= _presetEntries.Count)
        {
            return;
        }

        try
        {
            SetRunningState(false);
            string fullPath = _presetEntries[_cboPresets.SelectedIndex].FullPath;
            SimulationConfig loaded = _controller.LoadPresetFromFile(fullPath);
            SyncInputsFromConfig(loaded);
            _lblStatusText.Text = $"Đã nạp Preset: {loaded.ScenarioName}";
        }
        catch (TrafficSimulationException ex)
        {
            OnSimulationError(ex);
        }
    }

    private void OnRuntimePolicyChanged(object? sender, EventArgs e)
    {
        if (_suppressPolicyEvent || _cboPolicy.SelectedItem is not string code)
        {
            return;
        }

        try
        {
            _controller.SwapPolicyAtRuntime(code);
            _canvasPanel.Invalidate();
            _lblStatusText.Text = $"Đã hoán đổi chính sách tại Runtime sang: {code} (Strategy Pattern).";
        }
        catch (TrafficSimulationException ex)
        {
            OnSimulationError(ex);
        }
    }

    private void OnApplyConfigurationClicked(object? sender, EventArgs e)
    {
        try
        {
            SetRunningState(false);
            SimulationConfig current = _controller.Runner.Config;
            var updated = new SimulationConfig
            {
                ScenarioName = current.ScenarioName,
                Description = current.Description,
                PolicyCode = _cboPolicy.SelectedItem?.ToString() ?? "MAX_PRESSURE",
                IntegratorScheme = Enum.TryParse<IntegrationScheme>(_cboIntegrator.SelectedItem?.ToString(), out var scheme)
                    ? scheme
                    : IntegrationScheme.HeunRk2,
                TimeStepSeconds = (double)_nudDt.Value,
                MaxSimulationSteps = (int)_nudMaxSteps.Value,
                RandomSeed = (int)_nudSeed.Value,
                MaxTargetVehicles = current.MaxTargetVehicles,
                LaneLengthMeters = current.LaneLengthMeters,
                StopLinePositionMeters = current.StopLinePositionMeters,
                SaturationFlowVehPerHour = current.SaturationFlowVehPerHour,
                NorthArrivalVehPerHour = (double)_nudNorthFlow.Value,
                SouthArrivalVehPerHour = (double)_nudSouthFlow.Value,
                EastArrivalVehPerHour = (double)_nudEastFlow.Value,
                WestArrivalVehPerHour = (double)_nudWestFlow.Value,
                CarShare = current.CarShare,
                BusShare = current.BusShare,
                MotorbikeShare = current.MotorbikeShare,
                NorthSouthGreenSeconds = (double)_nudNsGreen.Value,
                EastWestGreenSeconds = (double)_nudEwGreen.Value,
                YellowSeconds = current.YellowSeconds,
                AllRedSeconds = current.AllRedSeconds
            };

            _controller.ApplyCustomConfiguration(updated);
        }
        catch (TrafficSimulationException ex)
        {
            OnSimulationError(ex);
        }
    }

    private void OnStepClicked(object? sender, EventArgs e)
    {
        SetRunningState(false);
        try
        {
            _controller.ExecuteSingleStep();
        }
        catch (TrafficSimulationException ex)
        {
            OnSimulationError(ex);
        }
    }

    private void OnSimulationTimerTick(object? sender, EventArgs e)
    {
        if (!_isRunning)
        {
            return;
        }

        try
        {
            for (int i = 0; i < _stepsPerTimerTick; i++)
            {
                if (_controller.Runner.IsCompleted)
                {
                    SetRunningState(false);
                    break;
                }
                _controller.ExecuteSingleStep();
            }
        }
        catch (TrafficSimulationException ex)
        {
            OnSimulationError(ex);
        }
    }

    private void OnExportClicked(object? sender, EventArgs e)
    {
        try
        {
            string outDir = AppPathResolver.GetOutputsDirectory();
            var (csvPath, canvasPng, chartPng) = _controller.ExportResults(outDir, _canvasPanel, _chartPanel);
            _lblStatusText.Text = $"Đã xuất CSV & PNG thành công vào thư mục outputs/";
            MessageBox.Show(
                this,
                $"Đã xuất đồng bộ dữ liệu thực nghiệm và hình ảnh khoa học:\n\n• CSV: {csvPath}\n• Ảnh Nút giao 2D: {canvasPng}\n• Ảnh Đồ thị KPI: {chartPng}",
                "Xuất Kết quả Thành công",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (TrafficSimulationException ex)
        {
            OnSimulationError(ex);
        }
    }

    private async void OnBenchmarkClicked(object? sender, EventArgs e)
    {
        try
        {
            SetRunningState(false);
            _btnBenchmark.Enabled = false;
            _btnBenchmark.Text = "⏳ Đang chạy...";
            _lblStatusText.Text = "Đang chạy Benchmark bất đồng bộ trên 4 mức tải N x 3 chính sách...";

            IReadOnlyList<BenchmarkRecord> records = await _controller.RunMultiScaleBenchmarkAsync();
            PopulateBenchmarkGrid(records);
            string csvPath = _controller.ExportBenchmarkCsv(AppPathResolver.GetOutputsDirectory(), records);
            _lblStatusText.Text = $"Hoàn tất Benchmark đa cỡ N! Đã lưu bảng đối chiếu tại: {Path.GetFileName(csvPath)}";
        }
        catch (TrafficSimulationException ex)
        {
            OnSimulationError(ex);
        }
        finally
        {
            _btnBenchmark.Enabled = true;
            _btnBenchmark.Text = "⚡ Benchmark N";
        }
    }

    private void SetRunningState(bool running)
    {
        _isRunning = running;
        if (_isRunning)
        {
            _simTimer.Start();
            _btnStartPause.Text = "⏸ Tạm dừng";
            _btnStartPause.BackColor = Color.FromArgb(217, 119, 6);
        }
        else
        {
            _simTimer.Stop();
            _btnStartPause.Text = "▶ Chạy (Start)";
            _btnStartPause.BackColor = Color.FromArgb(22, 163, 74);
        }
    }

    private void AppendStepRow(StepMetricsSnapshot s)
    {
        if (_gridSteps.Rows.Count > 300)
        {
            _gridSteps.Rows.RemoveAt(0);
        }

        int rowIdx = _gridSteps.Rows.Add(
            s.StepIndex,
            $"{s.TimeSeconds:F2}",
            s.ActivePhaseName,
            s.NorthSouthQueueCount,
            s.EastWestQueueCount,
            s.ActiveVehicleCount,
            s.TotalExitedCount,
            $"{s.MeanSpeedMps:F2}",
            $"{s.AverageWaitTimeSeconds:F2}",
            $"{s.ThroughputVehiclesPerMin:F2}");

        _gridSteps.FirstDisplayedScrollingRowIndex = Math.Max(0, rowIdx);
    }

    private void UpdateStatusBar(StepMetricsSnapshot s, string message)
    {
        _lblStatusText.Text = message;
        _lblKpiSummary.Text =
            $"t={s.TimeSeconds:F1}s | Hàng đợi={s.TotalQueueCount} xe | v̄={s.MeanSpeedMps:F2} m/s | Chờ TB={s.AverageWaitTimeSeconds:F2} s | Thông lượng={s.ThroughputVehiclesPerMin:F1} xe/phút";
    }

    private static Button CreateToolbarButton(string text, Point location, int width, Color bgColor)
    {
        var btn = new Button
        {
            Text = text,
            Location = location,
            Size = new Size(width, 32),
            BackColor = bgColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }

    private static void AddSectionHeader(Control parent, string title, ref int y)
    {
        var lbl = new Label
        {
            Text = title,
            Location = new Point(10, y),
            Size = new Size(256, 20),
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 58, 138)
        };
        parent.Controls.Add(lbl);
        y += 22;
    }

    private static void AddFieldLabel(Control parent, string text, ref int y)
    {
        var lbl = new Label
        {
            Text = text,
            Location = new Point(12, y),
            Size = new Size(254, 17),
            Font = new Font("Segoe UI", 8.2f)
        };
        parent.Controls.Add(lbl);
        y += 18;
    }

    private static NumericUpDown AddNumericRow(
        Control parent,
        string caption,
        decimal min,
        decimal max,
        decimal increment,
        int decimals,
        decimal initial,
        ref int y)
    {
        var lbl = new Label
        {
            Text = caption,
            Location = new Point(12, y + 3),
            Size = new Size(164, 20),
            Font = new Font("Segoe UI", 8.2f)
        };

        var nud = new NumericUpDown
        {
            Location = new Point(178, y),
            Size = new Size(88, 23),
            Minimum = min,
            Maximum = max,
            Increment = increment,
            DecimalPlaces = decimals,
            Value = initial,
            TextAlign = HorizontalAlignment.Right
        };

        parent.Controls.Add(lbl);
        parent.Controls.Add(nud);
        y += 27;
        return nud;
    }
}
