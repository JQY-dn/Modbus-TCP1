using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace Modbus_TCP
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // ─── 依赖项 ───────────────────────────────────────────────
        private ModbusTcpClient _modbusClient;
        private ModbusSimulator _simulator;           // ← 内置模拟器
        private CancellationTokenSource _pollCts;
        private int _pollCount = 0;

        // ─── 数据绑定集合 ──────────────────────────────────────────
        public ObservableCollection<LogEntry> LogEntries = new();
        public ObservableCollection<BitItem> CoilItems = new();
        public ObservableCollection<RegisterItem> RegItems = new();
        public ObservableCollection<BitItem> DIItems = new();

        public MainWindow()
        {
            InitializeComponent();
            LogList.ItemsSource = LogEntries;
            CoilResultList.ItemsSource = CoilItems;
            RegResultList.ItemsSource = RegItems;
            DIResultList.ItemsSource = DIItems;

            AddLog("[系统] 工业通信练习平台已启动 - Modbus TCP 模块", LogLevel.Info);
            AddLog("[提示] 点击「启动模拟器」按钮，再点击「连接」即可开始练习", LogLevel.Warning);
        }

        // ══════════════════════════════════════════════════════════════
        //  连接 / 断开
        // ══════════════════════════════════════════════════════════════
        private async void BtnConnect_Click(object sender, RoutedEventArgs e)
        {
            string ip = TxtIpAddress.Text.Trim();
            int port = ParseInt(TxtPort.Text, 502);
            byte slaveId = (byte)ParseInt(TxtSlaveId.Text, 1);
            int timeout = ParseInt(TxtTimeout.Text, 3000);

            AddLog($"[连接] 正在连接 {ip}:{port}，从站ID={slaveId}，超时={timeout}ms ...", LogLevel.Info);

            _modbusClient = new ModbusTcpClient(ip, port, slaveId, timeout);
            bool ok = await _modbusClient.ConnectAsync();

            if (ok)
            {
                SetConnected(true);
                AddLog($"[连接] ✓ 连接成功！{ip}:{port}", LogLevel.Success);
            }
            else
            {
                AddLog($"[连接] ✗ 连接失败，请检查目标地址和端口", LogLevel.Error);
            }
        }

        private void BtnDisconnect_Click(object sender, RoutedEventArgs e)
        {
            StopPolling();
            _modbusClient?.Disconnect();
            SetConnected(false);
            AddLog("[连接] 已断开连接", LogLevel.Warning);
        }

        // ══════════════════════════════════════════════════════════════
        //  内置模拟器 启动 / 停止
        // ══════════════════════════════════════════════════════════════
        private async void BtnStartSim_Click(object sender, RoutedEventArgs e)
        {
            int port = ParseInt(TxtPort.Text, 502);
            AddLog($"[模拟器] 正在启动，端口 {port} ...", LogLevel.Info);

            _simulator = new ModbusSimulator(port);
            _simulator.OnLog += msg => AddLog(msg, LogLevel.Info);

            BtnStartSim.IsEnabled = false;

            bool started = false;
            try
            {
                var startTask = _simulator.StartAsync();
                // 给 500ms 让监听器真正绑定端口
                await Task.Delay(500);
                started = _simulator.IsRunning;
                _ = startTask; // 让它在后台跑
            }
            catch (Exception ex)
            {
                AddLog($"[模拟器] 启动异常: {ex.Message}", LogLevel.Error);
            }

            if (started)
            {
                SimDot.Fill = new SolidColorBrush(Color.FromRgb(78, 205, 196));
                SimStatusText.Text = $" · 运行中 (:{port})";
                BtnStopSim.IsEnabled = true;
                BtnStartSim.IsEnabled = false;

                // 自动填好连接地址
                TxtIpAddress.Text = "127.0.0.1";
                TxtPort.Text = port.ToString();

                AddLog($"[模拟器] ✓ 启动成功！现在可以点击「连接」按钮", LogLevel.Success);
                AddLog("[模拟器] 预置数据 → 线圈[0]=ON, 寄存器[0]=1500 [1]=380 [2]=25 [3]=650", LogLevel.Success);
            }
            else
            {
                BtnStartSim.IsEnabled = true;
                AddLog($"[模拟器] ✗ 启动失败，端口 {port} 可能被占用，尝试换一个端口（如 5020）", LogLevel.Error);
            }
        }

        private void BtnStopSim_Click(object sender, RoutedEventArgs e)
        {
            // 如果客户端还连着，先断开
            if (_modbusClient?.IsConnected == true)
            {
                StopPolling();
                _modbusClient.Disconnect();
                SetConnected(false);
            }
            _simulator?.Stop();
            _simulator = null;

            SimDot.Fill = new SolidColorBrush(Color.FromRgb(255, 107, 107));
            SimStatusText.Text = " · 未运行";
            BtnStopSim.IsEnabled = false;
            BtnStartSim.IsEnabled = true;
            AddLog("[模拟器] 已停止", LogLevel.Warning);
        }

        private void SetConnected(bool connected)
        {
            StatusDot.Fill = connected ? new SolidColorBrush(Color.FromRgb(78, 205, 196))
                                        : new SolidColorBrush(Color.FromRgb(255, 107, 107));
            StatusText.Text = connected ? "已连接" : "未连接";
            StatusText.Foreground = connected ? new SolidColorBrush(Color.FromRgb(78, 205, 196))
                                              : new SolidColorBrush(Color.FromRgb(122, 128, 153));

            BtnConnect.IsEnabled = !connected;
            BtnDisconnect.IsEnabled = connected;

            BtnReadCoils.IsEnabled = connected;
            BtnWriteCoil.IsEnabled = connected;
            BtnReadRegisters.IsEnabled = connected;
            BtnWriteRegister.IsEnabled = connected;
            BtnWriteMultiReg.IsEnabled = connected;
            BtnReadDI.IsEnabled = connected;
            BtnStartPoll.IsEnabled = connected;
        }

        // ══════════════════════════════════════════════════════════════
        //  FC01 - 读线圈
        // ══════════════════════════════════════════════════════════════
        private async void BtnReadCoils_Click(object sender, RoutedEventArgs e)
        {
            int start = ParseInt(TxtCoilAddress.Text, 0);
            int count = ParseInt(TxtCoilCount.Text, 8);
            AddLog($"[FC01] 读线圈 起始={start} 数量={count}", LogLevel.Info);

            var sw = Stopwatch.StartNew();
            var result = await _modbusClient.ReadCoilsAsync((ushort)start, (ushort)count);
            sw.Stop();

            if (result != null)
            {
                AddLog($"[FC01] ✓ 响应 {sw.ElapsedMilliseconds}ms | 原始: {BitArrayToHex(result)}", LogLevel.Success);
                CoilItems.Clear();
                for (int i = 0; i < result.Length; i++)
                {
                    CoilItems.Add(new BitItem
                    {
                        Address = $"#{start + i}",
                        Value = result[i] ? "ON" : "OFF",
                        Background = result[i]
                            ? new SolidColorBrush(Color.FromArgb(80, 78, 205, 196))
                            : new SolidColorBrush(Color.FromRgb(30, 34, 43)),
                        TextColor = result[i]
                            ? new SolidColorBrush(Color.FromRgb(78, 205, 196))
                            : new SolidColorBrush(Color.FromRgb(122, 128, 153))
                    });
                }
            }
            else
            {
                AddLog("[FC01] ✗ 读取失败", LogLevel.Error);
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  FC05 - 写单线圈
        // ══════════════════════════════════════════════════════════════
        private async void BtnWriteCoil_Click(object sender, RoutedEventArgs e)
        {
            int addr = ParseInt(TxtCoilWriteAddr.Text, 0);
            bool value = CmbCoilValue.SelectedIndex == 0;
            AddLog($"[FC05] 写线圈 地址={addr} 值={value}", LogLevel.Info);

            var sw = Stopwatch.StartNew();
            bool ok = await _modbusClient.WriteSingleCoilAsync((ushort)addr, value);
            sw.Stop();

            AddLog(ok ? $"[FC05] ✓ 写入成功 {sw.ElapsedMilliseconds}ms"
                      : "[FC05] ✗ 写入失败", ok ? LogLevel.Success : LogLevel.Error);
        }

        // ══════════════════════════════════════════════════════════════
        //  FC03 - 读保持寄存器
        // ══════════════════════════════════════════════════════════════
        private async void BtnReadRegisters_Click(object sender, RoutedEventArgs e)
        {
            int start = ParseInt(TxtRegAddress.Text, 0);
            int count = ParseInt(TxtRegCount.Text, 10);
            AddLog($"[FC03] 读保持寄存器 起始={start} 数量={count}", LogLevel.Info);

            var sw = Stopwatch.StartNew();
            var result = await _modbusClient.ReadHoldingRegistersAsync((ushort)start, (ushort)count);
            sw.Stop();

            if (result != null)
            {
                string hex = string.Join(" ", result.Select(v => v.ToString("X4")));
                AddLog($"[FC03] ✓ {sw.ElapsedMilliseconds}ms | HEX: {hex}", LogLevel.Success);
                RegItems.Clear();
                for (int i = 0; i < result.Length; i++)
                {
                    RegItems.Add(new RegisterItem
                    {
                        AddressLabel = $"[{start + i:D5}]",
                        DecValue = result[i].ToString(),
                        HexValue = $"0x{result[i]:X4}",
                        BinPreview = Convert.ToString(result[i], 2).PadLeft(16, '0').Substring(0, 8) + "…"
                    });
                }
            }
            else
            {
                AddLog("[FC03] ✗ 读取失败", LogLevel.Error);
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  FC06 - 写单寄存器
        // ══════════════════════════════════════════════════════════════
        private async void BtnWriteRegister_Click(object sender, RoutedEventArgs e)
        {
            int addr = ParseInt(TxtRegWriteAddr.Text, 0);
            ushort value = (ushort)ParseInt(TxtRegWriteValue.Text, 0);
            AddLog($"[FC06] 写单寄存器 地址={addr} 值={value} (0x{value:X4})", LogLevel.Info);

            var sw = Stopwatch.StartNew();
            bool ok = await _modbusClient.WriteSingleRegisterAsync((ushort)addr, value);
            sw.Stop();

            AddLog(ok ? $"[FC06] ✓ 写入成功 {sw.ElapsedMilliseconds}ms"
                      : "[FC06] ✗ 写入失败", ok ? LogLevel.Success : LogLevel.Error);
        }

        // ══════════════════════════════════════════════════════════════
        //  FC16 - 批量写寄存器
        // ══════════════════════════════════════════════════════════════
        private async void BtnWriteMultiRegisters_Click(object sender, RoutedEventArgs e)
        {
            int startAddr = ParseInt(TxtRegWriteAddr.Text, 0);
            var parts = TxtMultiWriteValues.Text.Split(',');
            var values = parts.Select(p => (ushort)ParseInt(p.Trim(), 0)).ToArray();
            AddLog($"[FC16] 批量写寄存器 起始={startAddr} 数量={values.Length}", LogLevel.Info);

            var sw = Stopwatch.StartNew();
            bool ok = await _modbusClient.WriteMultipleRegistersAsync((ushort)startAddr, values);
            sw.Stop();

            AddLog(ok ? $"[FC16] ✓ 写入成功 {sw.ElapsedMilliseconds}ms"
                      : "[FC16] ✗ 写入失败", ok ? LogLevel.Success : LogLevel.Error);
        }

        // ══════════════════════════════════════════════════════════════
        //  FC02 - 读离散输入
        // ══════════════════════════════════════════════════════════════
        private async void BtnReadDI_Click(object sender, RoutedEventArgs e)
        {
            int start = ParseInt(TxtDIAddress.Text, 0);
            int count = ParseInt(TxtDICount.Text, 8);
            AddLog($"[FC02] 读离散输入 起始={start} 数量={count}", LogLevel.Info);

            var result = await _modbusClient.ReadDiscreteInputsAsync((ushort)start, (ushort)count);
            if (result != null)
            {
                AddLog($"[FC02] ✓ 读取成功", LogLevel.Success);
                UpdateDIDisplay(result, start);
            }
            else AddLog("[FC02] ✗ 读取失败", LogLevel.Error);
        }

        private void UpdateDIDisplay(bool[] result, int startAddr)
        {
            DIItems.Clear();
            for (int i = 0; i < result.Length; i++)
            {
                DIItems.Add(new BitItem
                {
                    Address = $"DI{startAddr + i}",
                    Value = result[i] ? "1" : "0",
                    Background = result[i]
                        ? new SolidColorBrush(Color.FromArgb(80, 176, 107, 255))
                        : new SolidColorBrush(Color.FromRgb(30, 34, 43)),
                    TextColor = result[i]
                        ? new SolidColorBrush(Color.FromRgb(176, 107, 255))
                        : new SolidColorBrush(Color.FromRgb(122, 128, 153))
                });
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  自动轮询
        // ══════════════════════════════════════════════════════════════
        private void BtnStartPoll_Click(object sender, RoutedEventArgs e)
        {
            int interval = ParseInt(TxtPollInterval.Text, 1000);
            _pollCts = new CancellationTokenSource();
            _pollCount = 0;
            BtnStartPoll.IsEnabled = false;
            BtnStopPoll.IsEnabled = true;
            AddLog($"[轮询] 启动自动轮询，间隔={interval}ms", LogLevel.Warning);

            Task.Run(async () =>
            {
                while (!_pollCts.Token.IsCancellationRequested)
                {
                    var sw = Stopwatch.StartNew();
                    int startR = ParseInt(TxtRegAddress.Text, 0);
                    int countR = ParseInt(TxtRegCount.Text, 10);
                    var result = await _modbusClient.ReadHoldingRegistersAsync((ushort)startR, (ushort)countR);
                    sw.Stop();

                    Dispatcher.Invoke(() =>
                    {
                        _pollCount++;
                        TxtPollCount.Text = _pollCount.ToString();
                        TxtResponseTime.Text = $"{sw.ElapsedMilliseconds} ms";

                        if (result != null)
                        {
                            RegItems.Clear();
                            for (int i = 0; i < result.Length; i++)
                            {
                                RegItems.Add(new RegisterItem
                                {
                                    AddressLabel = $"[{startR + i:D5}]",
                                    DecValue = result[i].ToString(),
                                    HexValue = $"0x{result[i]:X4}",
                                    BinPreview = Convert.ToString(result[i], 2).PadLeft(16, '0').Substring(0, 8) + "…"
                                });
                            }
                            if (ChkShowRaw.IsChecked == true && _pollCount % 5 == 0)
                                AddLog($"[轮询#{_pollCount}] FC03 OK {sw.ElapsedMilliseconds}ms", LogLevel.Success);
                        }
                        else
                        {
                            AddLog($"[轮询#{_pollCount}] ✗ 读取失败", LogLevel.Error);
                        }
                    });

                    try { await Task.Delay(interval, _pollCts.Token); }
                    catch (TaskCanceledException) { break; }
                }
            });
        }

        private void BtnStopPoll_Click(object sender, RoutedEventArgs e) => StopPolling();

        private void StopPolling()
        {
            _pollCts?.Cancel();
            BtnStartPoll.IsEnabled = _modbusClient?.IsConnected ?? false;
            BtnStopPoll.IsEnabled = false;
            AddLog("[轮询] 已停止轮询", LogLevel.Warning);
        }

        // ══════════════════════════════════════════════════════════════
        //  日志系统
        // ══════════════════════════════════════════════════════════════
        private enum LogLevel { Info, Success, Warning, Error }

        private void AddLog(string message, LogLevel level = LogLevel.Info)
        {
            Dispatcher.InvokeAsync(() =>
            {
                string prefix = DateTime.Now.ToString("HH:mm:ss.fff");
                var entry = new LogEntry
                {
                    Text = $"[{prefix}] {message}",
                    Color = level switch
                    {
                        LogLevel.Success => new SolidColorBrush(Color.FromRgb(78, 205, 196)),
                        LogLevel.Warning => new SolidColorBrush(Color.FromRgb(255, 140, 66)),
                        LogLevel.Error => new SolidColorBrush(Color.FromRgb(255, 107, 107)),
                        _ => new SolidColorBrush(Color.FromRgb(122, 128, 153))
                    }
                };
                LogEntries.Add(entry);
                if (LogEntries.Count > 300) LogEntries.RemoveAt(0);
                LogScrollViewer.ScrollToEnd();
            });
        }

        private void BtnClearLog_Click(object sender, RoutedEventArgs e) => LogEntries.Clear();

        // ──── 工具方法 ────────────────────────────────────────────────
        private static int ParseInt(string text, int fallback)
            => int.TryParse(text.Trim(), out int v) ? v : fallback;

        private static string BitArrayToHex(bool[] bits)
        {
            var bytes = new System.Collections.BitArray(bits);
            byte[] arr = new byte[(bits.Length + 7) / 8];
            bytes.CopyTo(arr, 0);
            return BitConverter.ToString(arr).Replace("-", " ");
        }

        protected override void OnClosed(EventArgs e)
        {
            _pollCts?.Cancel();
            _modbusClient?.Disconnect();
            _simulator?.Stop();
            base.OnClosed(e);
        }
    }

    // ══════════════════════════════════════════════════════════════════
    //  数据模型
    // ══════════════════════════════════════════════════════════════════
    public class LogEntry
    {
        public string Text { get; set; }
        public SolidColorBrush Color { get; set; }
        public override string ToString() => Text;
    }

    public class BitItem
    {
        public string Address { get; set; }
        public string Value { get; set; }
        public SolidColorBrush Background { get; set; }
        public SolidColorBrush TextColor { get; set; }
    }

    public class RegisterItem
    {
        public string AddressLabel { get; set; }
        public string DecValue { get; set; }
        public string HexValue { get; set; }
        public string BinPreview { get; set; }
    }

  
    // ══════════════════════════════════════════════════════════════════
    public class ModbusTcpClient
    {
        private readonly string _ip;
        private readonly int _port;
        private readonly byte _slaveId;
        private readonly int _timeout;
        private TcpClient _tcp;
        private NetworkStream _stream;
        private ushort _transactionId = 0;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public bool IsConnected => _tcp?.Connected ?? false;

        public ModbusTcpClient(string ip, int port, byte slaveId, int timeout)
        {
            _ip = ip;
            _port = port;
            _slaveId = slaveId;
            _timeout = timeout;
        }

        public async Task<bool> ConnectAsync()
        {
            try
            {
                _tcp = new TcpClient();
                _tcp.SendTimeout = _timeout;
                _tcp.ReceiveTimeout = _timeout;
                await _tcp.ConnectAsync(_ip, _port);
                _stream = _tcp.GetStream();
                return true;
            }
            catch { return false; }
        }

        public void Disconnect()
        {
            _stream?.Close();
            _tcp?.Close();
        }

        // ── FC01: 读线圈 ──────────────────────────────────────────────
        public async Task<bool[]> ReadCoilsAsync(ushort startAddr, ushort count)
        {
            byte[] req = BuildRequest(0x01, startAddr, count);
            byte[] res = await SendReceiveAsync(req);
            if (res == null || res.Length < 9) return null;

            int byteCount = res[8];
            var result = new bool[count];
            for (int i = 0; i < count; i++)
            {
                int byteIdx = i / 8;
                int bitIdx = i % 8;
                if (9 + byteIdx < res.Length)
                    result[i] = (res[9 + byteIdx] & (1 << bitIdx)) != 0;
            }
            return result;
        }

        // ── FC02: 读离散输入 ──────────────────────────────────────────
        public async Task<bool[]> ReadDiscreteInputsAsync(ushort startAddr, ushort count)
        {
            byte[] req = BuildRequest(0x02, startAddr, count);
            byte[] res = await SendReceiveAsync(req);
            if (res == null || res.Length < 9) return null;

            int byteCount = res[8];
            var result = new bool[count];
            for (int i = 0; i < count; i++)
            {
                int byteIdx = i / 8;
                int bitIdx = i % 8;
                if (9 + byteIdx < res.Length)
                    result[i] = (res[9 + byteIdx] & (1 << bitIdx)) != 0;
            }
            return result;
        }

        // ── FC03: 读保持寄存器 ────────────────────────────────────────
        public async Task<ushort[]> ReadHoldingRegistersAsync(ushort startAddr, ushort count)
        {
            byte[] req = BuildRequest(0x03, startAddr, count);
            byte[] res = await SendReceiveAsync(req);
            if (res == null || res.Length < 9 + count * 2) return null;

            var result = new ushort[count];
            for (int i = 0; i < count; i++)
                result[i] = (ushort)((res[9 + i * 2] << 8) | res[10 + i * 2]);
            return result;
        }

        // ── FC05: 写单线圈 ────────────────────────────────────────────
        public async Task<bool> WriteSingleCoilAsync(ushort addr, bool value)
        {
            ushort coilValue = value ? (ushort)0xFF00 : (ushort)0x0000;
            byte[] pdu = new byte[] {
                0x05,
                (byte)(addr >> 8), (byte)(addr & 0xFF),
                (byte)(coilValue >> 8), (byte)(coilValue & 0xFF)
            };
            byte[] req = BuildMbap(pdu);
            byte[] res = await SendReceiveAsync(req);
            return res != null && res.Length >= 12 && res[7] == 0x05;
        }

        // ── FC06: 写单寄存器 ──────────────────────────────────────────
        public async Task<bool> WriteSingleRegisterAsync(ushort addr, ushort value)
        {
            byte[] pdu = new byte[] {
                0x06,
                (byte)(addr >> 8), (byte)(addr & 0xFF),
                (byte)(value >> 8), (byte)(value & 0xFF)
            };
            byte[] req = BuildMbap(pdu);
            byte[] res = await SendReceiveAsync(req);
            return res != null && res.Length >= 12 && res[7] == 0x06;
        }

        // ── FC16: 批量写寄存器 ────────────────────────────────────────
        public async Task<bool> WriteMultipleRegistersAsync(ushort startAddr, ushort[] values)
        {
            int n = values.Length;
            var pdu = new byte[6 + n * 2];
            pdu[0] = 0x10;
            pdu[1] = (byte)(startAddr >> 8); pdu[2] = (byte)(startAddr & 0xFF);
            pdu[3] = (byte)(n >> 8); pdu[4] = (byte)(n & 0xFF);
            pdu[5] = (byte)(n * 2);
            for (int i = 0; i < n; i++)
            {
                pdu[6 + i * 2] = (byte)(values[i] >> 8);
                pdu[6 + i * 2 + 1] = (byte)(values[i] & 0xFF);
            }
            byte[] req = BuildMbap(pdu);
            byte[] res = await SendReceiveAsync(req);
            return res != null && res.Length >= 12 && res[7] == 0x10;
        }

        // ── 构建 MBAP + PDU ───────────────────────────────────────────
        private byte[] BuildRequest(byte functionCode, ushort startAddr, ushort quantity)
        {
            byte[] pdu = new byte[] {
                functionCode,
                (byte)(startAddr >> 8), (byte)(startAddr & 0xFF),
                (byte)(quantity >> 8),  (byte)(quantity & 0xFF)
            };
            return BuildMbap(pdu);
        }

        private byte[] BuildMbap(byte[] pdu)
        {
            ushort tid = ++_transactionId;
            ushort len = (ushort)(1 + pdu.Length); // UnitID + PDU
            var adu = new byte[6 + 1 + pdu.Length];
            // MBAP Header (6 bytes)
            adu[0] = (byte)(tid >> 8); 
            adu[1] = (byte)(tid & 0xFF); // Transaction ID
            adu[2] = 0x00; 
            adu[3] = 0x00;               // Protocol ID = 0
            adu[4] = (byte)(len >> 8); adu[5] = (byte)(len & 0xFF); // Length
            adu[6] = _slaveId;                                         // Unit ID
            Array.Copy(pdu, 0, adu, 7, pdu.Length);
            return adu;
        }

        // ── 发送 / 接收 ───────────────────────────────────────────────
        private async Task<byte[]> SendReceiveAsync(byte[] request)
        {
            if (!IsConnected) return null;
            await _lock.WaitAsync();
            try
            {
                await _stream.WriteAsync(request, 0, request.Length);

                // 读 MBAP Header (6 bytes)
                byte[] header = new byte[6];
                int read = 0;
                while (read < 6)
                {
                    int r = await _stream.ReadAsync(header, read, 6 - read);
                    if (r == 0) return null;
                    read += r;
                }

                int pduLen = (header[4] << 8) | header[5];
                byte[] pdu = new byte[pduLen];
                read = 0;
                while (read < pduLen)
                {
                    int r = await _stream.ReadAsync(pdu, read, pduLen - read);
                    if (r == 0) return null;
                    read += r;
                }

                // 检查异常响应 (功能码最高位置1)
                if (pdu.Length > 1 && (pdu[1] & 0x80) != 0)
                    return null; // Modbus Exception

                byte[] full = new byte[6 + pduLen];
                Array.Copy(header, full, 6);
                Array.Copy(pdu, 0, full, 6, pduLen);
                return full;
            }
            catch { return null; }
            finally { _lock.Release(); }
        }
    }
}