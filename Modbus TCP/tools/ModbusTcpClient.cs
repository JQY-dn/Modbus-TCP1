using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;

namespace Modbus_TCP.tools
{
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
