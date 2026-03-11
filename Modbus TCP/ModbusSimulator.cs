using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Modbus_TCP
{
    /// <summary>
    /// 内置 Modbus TCP 模拟器
    /// 支持 FC01/FC02/FC03/FC05/FC06/FC16
    /// 用法：直接在 WPF 项目中实例化，或独立控制台运行
    /// </summary>
    public class ModbusSimulator
    {
        // ── 模拟数据存储 ──────────────────────────────────────────────
        private readonly bool[] _coils = new bool[65536];   // FC01/FC05
        private readonly bool[] _discreteInputs = new bool[65536];   // FC02
        private readonly ushort[] _holdingRegs = new ushort[65536]; // FC03/FC06/FC16
        private readonly ushort[] _inputRegs = new ushort[65536]; // FC04

        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private readonly int _port;
        private Timer _dataSimTimer;

        public bool IsRunning { get; private set; }
        public event Action<string> OnLog;

        public ModbusSimulator(int port = 502)
        {
            _port = port;
            InitSimData();
        }

        /// <summary>
        /// 初始化模拟数据
        /// </summary>
        private void InitSimData()
        {
            // 模拟一些有意义的初始值
            _coils[0] = true;   // 启动信号
            _coils[1] = false;  // 停止信号
            _coils[2] = true;   // 运行状态
            _coils[3] = false;  // 故障状态

            _holdingRegs[0] = 1500;  // 转速 RPM
            _holdingRegs[1] = 380;   // 电压 V
            _holdingRegs[2] = 25;    // 电流 A (×0.1 = 2.5A)
            _holdingRegs[3] = 650;   // 温度 (×0.1 = 65.0℃)
            _holdingRegs[4] = 1000;  // 压力 (×0.01 = 10.00 bar)
            _holdingRegs[5] = 0x1234; // 测试十六进制值
            _holdingRegs[6] = 0xABCD;

            _discreteInputs[0] = true;  // 传感器1
            _discreteInputs[1] = false; // 传感器2
            _discreteInputs[2] = true;  // 传感器3
        }

        /// <summary>
        /// 启动模拟器（异步，在后台持续监听）
        /// </summary>
        public async Task StartAsync()
        {
            if (IsRunning) return;
            _cts = new CancellationTokenSource();

            try
            {
                _listener = new TcpListener(IPAddress.Any, _port);
                _listener.Start();
                IsRunning = true;                          // ← 绑定端口成功后立即标记
                Log($"[模拟器] 已启动，监听端口 {_port}");
                Log($"[模拟器] 预置数据: 寄存器[0]=1500(转速), [1]=380(电压), [2]=25(电流)");

                // 启动数据变化模拟（数值随时间轻微变化）
                _dataSimTimer = new Timer(SimulateDataChange, null, 2000, 1500);

                while (!_cts.Token.IsCancellationRequested)
                {
                    try
                    {
                        var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                        Log($"[模拟器] 新客户端连接: {client.Client.RemoteEndPoint}");
                        _ = HandleClientAsync(client, _cts.Token);
                    }
                    catch (OperationCanceledException) { break; }
                    catch (SocketException) when (_cts.Token.IsCancellationRequested) { break; }
                }
            }
            catch (Exception ex)
            {
                IsRunning = false;
                Log($"[模拟器] 启动失败: {ex.Message}");
            }
        }

        private void SimulateDataChange(object state)
        {
            // 模拟转速轻微波动
            var rnd = new Random();
            _holdingRegs[0] = (ushort)(1500 + rnd.Next(-50, 50));  // 转速 1450~1550
            _holdingRegs[2] = (ushort)(25 + rnd.Next(-3, 3));       // 电流波动
            _holdingRegs[3] = (ushort)(650 + rnd.Next(-5, 5));      // 温度波动
        }

        public void Stop()
        {
            _cts?.Cancel();
            _dataSimTimer?.Dispose();
            _listener?.Stop();
            IsRunning = false;
            Log("[模拟器] 已停止");
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
        {
            using var stream = client.GetStream();
            var buffer = new byte[260];

            try
            {
                while (!ct.IsCancellationRequested && client.Connected)
                {
                    // 读 MBAP Header
                    int read = 0;
                    while (read < 6)
                    {
                        int r = await stream.ReadAsync(buffer, read, 6 - read, ct);
                        if (r == 0) return;
                        read += r;
                    }

                    ushort transId = (ushort)((buffer[0] << 8) | buffer[1]);
                    int pduLen = (buffer[4] << 8) | buffer[5];

                    read = 0;
                    while (read < pduLen)
                    {
                        int r = await stream.ReadAsync(buffer, 6 + read, pduLen - read, ct);
                        if (r == 0) return;
                        read += r;
                    }

                    byte unitId = buffer[6];
                    byte fc = buffer[7];

                    byte[] response = BuildResponse(transId, unitId, fc, buffer, 8);
                    if (response != null)
                        await stream.WriteAsync(response, 0, response.Length, ct);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log($"[模拟器] 客户端异常: {ex.Message}");
            }
            finally
            {
                client.Close();
                Log("[模拟器] 客户端断开");
            }
        }

        private byte[] BuildResponse(ushort tid, byte uid, byte fc, byte[] req, int pduStart)
        {
            ushort startAddr = (ushort)((req[pduStart] << 8) | req[pduStart + 1]);
            ushort quantity = (ushort)((req[pduStart + 2] << 8) | req[pduStart + 3]);

            List<byte> pdu = new();

            switch (fc)
            {
                case 0x01: // Read Coils
                    pdu.Add(0x01);
                    AppendBitPdu(pdu, _coils, startAddr, quantity);
                    Log($"[FC01] 读线圈 addr={startAddr} qty={quantity}");
                    break;

                case 0x02: // Read Discrete Inputs
                    pdu.Add(0x02);
                    AppendBitPdu(pdu, _discreteInputs, startAddr, quantity);
                    Log($"[FC02] 读离散输入 addr={startAddr} qty={quantity}");
                    break;

                case 0x03: // Read Holding Registers
                    pdu.Add(0x03);
                    pdu.Add((byte)(quantity * 2));
                    for (int i = 0; i < quantity; i++)
                    {
                        ushort v = _holdingRegs[startAddr + i];
                        pdu.Add((byte)(v >> 8));
                        pdu.Add((byte)(v & 0xFF));
                    }
                    Log($"[FC03] 读保持寄存器 addr={startAddr} qty={quantity}");
                    break;

                case 0x05: // Write Single Coil
                    ushort coilVal = (ushort)((req[pduStart + 2] << 8) | req[pduStart + 3]);
                    _coils[startAddr] = coilVal == 0xFF00;
                    pdu.AddRange(new byte[] { 0x05, req[pduStart], req[pduStart + 1], req[pduStart + 2], req[pduStart + 3] });
                    Log($"[FC05] 写线圈 addr={startAddr} val={_coils[startAddr]}");
                    break;

                case 0x06: // Write Single Register
                    ushort regVal = (ushort)((req[pduStart + 2] << 8) | req[pduStart + 3]);
                    _holdingRegs[startAddr] = regVal;
                    pdu.AddRange(new byte[] { 0x06, req[pduStart], req[pduStart + 1], req[pduStart + 2], req[pduStart + 3] });
                    Log($"[FC06] 写寄存器 addr={startAddr} val={regVal}");
                    break;

                case 0x10: // Write Multiple Registers
                    byte byteCount = req[pduStart + 4];
                    for (int i = 0; i < quantity; i++)
                    {
                        int offset = pduStart + 5 + i * 2;
                        _holdingRegs[startAddr + i] = (ushort)((req[offset] << 8) | req[offset + 1]);
                    }
                    pdu.AddRange(new byte[] { 0x10, req[pduStart], req[pduStart + 1], req[pduStart + 2], req[pduStart + 3] });
                    Log($"[FC16] 批量写寄存器 addr={startAddr} qty={quantity}");
                    break;

                default:
                    // Modbus 异常响应
                    pdu.AddRange(new byte[] { (byte)(fc | 0x80), 0x01 });
                    break;
            }

            // 组装 ADU
            ushort len = (ushort)(1 + pdu.Count);
            var adu = new byte[6 + 1 + pdu.Count];
            adu[0] = (byte)(tid >> 8); adu[1] = (byte)(tid & 0xFF);
            adu[2] = 0x00; adu[3] = 0x00;
            adu[4] = (byte)(len >> 8); adu[5] = (byte)(len & 0xFF);
            adu[6] = uid;
            pdu.CopyTo(adu, 7);
            return adu;
        }

        private static void AppendBitPdu(List<byte> pdu, bool[] source, ushort start, ushort count)
        {
            int byteCount = (count + 7) / 8;
            pdu.Add((byte)byteCount);
            for (int b = 0; b < byteCount; b++)
            {
                byte val = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    int idx = start + b * 8 + bit;
                    if (idx < source.Length && source[idx])
                        val |= (byte)(1 << bit);
                }
                pdu.Add(val);
            }
        }

        // 直接读写寄存器（供UI控制）
        public void SetRegister(ushort addr, ushort value) => _holdingRegs[addr] = value;
        public ushort GetRegister(ushort addr) => _holdingRegs[addr];
        public void SetCoil(ushort addr, bool value) => _coils[addr] = value;

        private void Log(string msg) => OnLog?.Invoke(msg);
    }
}
