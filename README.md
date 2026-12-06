# SciTraffic Workbench v2026 — Nhóm 41 (MI4090)

**Đề tài:** Mô phỏng dòng chảy giao thông đô thị và điều khiển đèn tín hiệu tại nút giao  
**Loại đề tài:** Ứng dụng Khoa học Tính toán (KHTT) — Nhánh C (kết hợp Động lực học vi mô ODE & Điều khiển Hệ rời rạc)  
**Học phần:** Lập trình Hướng đối tượng (`MI4090` – K69, Khoa Toán – Tin, Đại học Bách khoa Hà Nội)  
**Sinh viên thực hiện:** Nguyễn Xuân Bắc — MSSV: `202418845` (Nhóm 01 sinh viên — Mã nhóm: **41**)  
**Kho mã nguồn GitHub:** https://github.com/bbangduong810-sudo/TrafficFlowSim_Nhom41_v2026

---

## 1. Kiến trúc Phân tầng (Clean 3-Tier Headless Core)

```text
TrafficFlowSim_Nhom41_v2026/
├── TrafficSim.sln
├── src/
│   ├── TrafficSim.Core/          # Tầng Lõi Toán học & Miền thuần C# (0 phụ thuộc WinForms/Drawing)
│   │   ├── Common/               # Value Objects bất biến: Vector2D, KinematicState, SignalTimingPlan, StepMetricsSnapshot
│   │   ├── Domain/               # Thực thể miền: Vehicle (Car, Bus, Motorbike), TrafficLight, ApproachLane, Intersection
│   │   ├── Physics/              # Mô hình IDM (Treiber 2000) & Bộ giải ODE Explicit Euler O(h) / Heun RK2 O(h^2)
│   │   ├── Controllers/          # TrafficLightController & 3 Chính sách: FixedCycle, WebsterOptimal, MaxPressureAdaptive
│   │   ├── Patterns/             # GoF Patterns: State, Strategy, Observer, Factory Method
│   │   ├── Engine/               # SimulationRunner, AnalyticalGroundTruth (Newton-Raphson), BenchmarkEngine
│   │   └── Exceptions/           # Cây CustomException chặn chia 0, NaN/Inf, xung đột pha đèn, không hội tụ
│   ├── TrafficSim.IO/            # Đọc/ghi cấu hình JSON ngoài, SplitMix64 Seed PRNG, Xuất dữ liệu CSV chuẩn hóa
│   └── TrafficSim.UI/            # WinForms Workbench 3 vùng: Hoạt ảnh 2D GDI+ DoubleBuffered, Đồ thị KPI & Bảng bước
├── tests/
│   └── TrafficSim.Core.Tests/    # Bộ kiểm thử tự động xUnit Headless (26 ca: Unit + Stub/Fake/Spy + Kiểm chứng sâu)
├── data/
│   ├── config.json               # Tệp cấu hình mặc định & Seed tái lập ngoài mã nguồn (0 hard-code)
│   ├── presets/                  # 4 kịch bản thực nghiệm nạp 1-click (.json)
│   └── ground_truth/             # Nguồn công thức giải tích & giá trị đối chứng độc lập
└── docs/                         # Slide báo cáo (.pptx), Báo cáo chính thức (.pdf), Checklist (.xlsx) & Hình minh họa
```

---

## 2. Hướng dẫn Biên dịch & Chạy Clean-Room (≤ 1 phút)

### Yêu cầu môi trường
- **.NET SDK 10.0+** trên hệ điều hành Windows 10/11 (hỗ trợ WinForms cho giao diện trực quan; tầng `Core` và `Tests` chạy đa nền tảng Headless).

### Bước 1: Khôi phục gói & Biên dịch toàn bộ Solution
Mở PowerShell hoặc Command Prompt tại thư mục gốc `TrafficFlowSim_Nhom41_v2026`:

```powershell
dotnet restore TrafficSim.sln
dotnet build TrafficSim.sln -c Release
```

### Bước 2: Chạy bộ Kiểm thử Tự động xUnit (Headless — Không cần mở GUI)
```powershell
dotnet test tests/TrafficSim.Core.Tests/TrafficSim.Core.Tests.csproj -c Release
```

### Bước 3: Khởi chạy Giao diện Mô phỏng Khoa học (WinForms Workbench)
```powershell
dotnet run --project src/TrafficSim.UI/TrafficSim.UI.csproj -c Release
```

---

## 3. Tóm tắt Khối lượng & Đối chiếu Checklist MI4090 (Nhóm 01 SV)

| Hạng mục Checklist | Định mức 1 SV | Thực đạt Nhóm 41 | Minh chứng Mã nguồn |
| :--- | :---: | :---: | :--- |
| Phương pháp / Chính sách tự cài lõi | ≥ 2 | **3 chính sách + 2 bộ tích phân ODE** | `FixedCyclePolicy`, `WebsterOptimalPolicy`, `MaxPressureAdaptivePolicy` + `ExplicitEuler`/`HeunRk2` |
| Use Case điều khiển | ≥ 5 | **6 Use Cases** | Nạp Preset, Cấu hình/Đổi PP Runtime, Start/Pause/Speed, Step đơn, Reset/Seed, Xuất CSV/PNG & Benchmark |
| Lớp VO / Domain thực chất | ≥ 8 | **12 lớp thực chất** | `Vector2D`, `KinematicState`, `IdmParameters`, `SignalTimingPlan`, `StepMetricsSnapshot`, `Vehicle`, `Car`, `Bus`, `Motorbike`, `TrafficLight`, `ApproachLane`, `Intersection` |
| Tổng lớp thực chất trên UML | ≥ 12 | **22 lớp & interface** | Khớp 100% chữ ký, visibility và 6 quan hệ UML 2.5 |
| Mẫu thiết kế GoF (≥ 2 nhóm) | ≥ 2 | **4 mẫu (2 nhóm)** | **Creational:** `Factory Method` (`MixedUrbanVehicleFactory`); **Behavioral:** `State`, `Strategy`, `Observer` |
| Dạng hiển thị khoa học | ≥ 2 | **3 dạng đồng bộ** | (1) Hoạt ảnh 2D nút giao Đề-các `[m]`, (2) Đồ thị KPI thời gian thực, (3) Bảng số liệu bước & Benchmark |
| Bộ kịch bản Preset & Cỡ N | ≥ 4 / ≥ 3 | **4 Presets / 4 cỡ N** | `01_analytical`, `02_rush_hour`, `03_stress_test`, `04_degenerate` & Benchmark `N = 60, 150, 300, 500` |
| Kiểm thử tự động xUnit | ≥ 14 | **26 Tests (100% PASS)** | Dung sai `ε`, 0 dùng `==` cho số thực, 3 Test Doubles (`Spy`, `Fake`, `Stub`) & 8 ca kiểm chứng sâu |

---

## 4. Hướng dẫn Thử nghiệm Mở rộng Live OCP (2–3 phút khi Vấn đáp)
Để thêm một chính sách điều khiển đèn mới (ví dụ `GreenWavePolicy`) **mà không sửa bất kỳ lớp cũ nào**:
1. Tạo lớp mới cài đặt giao diện `ISignalControlPolicy` (`ComputeGreenDuration`, `ShouldTerminateGreenEarly`).
2. Đăng ký 1 dòng tại Composition Root (`Program.cs`):
   ```csharp
   SignalPolicyRegistry.Register("GREEN_WAVE", () => new GreenWavePolicy());
   ```
3. Chạy ứng dụng và chọn ngay chính sách mới tại Runtime.
