# Modbus TCP
# 工业通信练习平台 - 学习路线指南

## 项目结构

```
IndustrialComm/
├── ModbusTCP/                  ← 第一阶段（当前）
│   ├── ModbusTCPClient.csproj
│   ├── App.xaml / App.xaml.cs
│   ├── MainWindow.xaml          ← WPF UI
│   ├── MainWindow.xaml.cs       ← 业务逻辑
│   └── ModbusSimulator.cs       ← 内置模拟器（无需实物）
│
├── OpcUA/                       ← 第二阶段（开发中）
├── S7Siemens/                   ← 第三阶段（待开发）
├── EtherNetIP/                  ← 第四阶段（待开发）
└── SerialPort/                  ← 第五阶段（待开发）
```

---

## 第一阶段：Modbus TCP

### 快速启动

**环境要求**
- .NET 8 SDK
- Visual Studio 2022 / Rider / VS Code + C# 插件

**运行步骤**
```bash
cd ModbusTCP
dotnet run
```

**无 PLC 测试方案（三选一）**

| 方案 | 说明 | 推荐度 |
|------|------|--------|
| 内置模拟器 | 在代码中调用 `ModbusSimulator`，无需外部软件 | ⭐⭐⭐ |
| ModRSsim2 | 免费 Windows 软件，图形化界面 | ⭐⭐⭐ |
| Diagslave | 命令行 Modbus Slave，Linux/Windows | ⭐⭐ |

**启用内置模拟器**（在 `App.xaml.cs` 中添加）：
```csharp
// 在 App.xaml.cs OnStartup 中：
var sim = new ModbusSimulator(502);
sim.OnLog += msg => Debug.WriteLine(msg);
_ = sim.StartAsync();
```

---

### Modbus 协议知识点

#### ADU 报文结构（Modbus TCP）
```
┌─────────────────────────────────────────────────┐
│              MBAP Header (6 bytes)               │
├──────────┬──────────┬──────────┬─────────────────┤
│ Trans ID │ Proto ID │  Length  │   Unit ID (1B)  │
│  2 bytes │  2 bytes │  2 bytes │                 │
├──────────┴──────────┴──────────┴─────────────────┤
│                   PDU                            │
├────────────────┬────────────────────────────────┤
│ Function Code  │          Data                  │
│    (1 byte)    │                                │
└────────────────┴────────────────────────────────┘
```

#### 功能码对照表
| FC  | 功能           | 数据类型      | 读/写 |
|-----|----------------|---------------|-------|
| 01  | Read Coils     | 位（线圈）    | 读    |
| 02  | Read Discrete  | 位（输入）    | 读    |
| 03  | Read Holding   | 16位寄存器    | 读    |
| 04  | Read Input Reg | 16位寄存器    | 读    |
| 05  | Write Single Coil | 位         | 写    |
| 06  | Write Single Reg  | 16位        | 写    |
| 15  | Write Multiple Coils | 位      | 写    |
| 16  | Write Multiple Reg   | 16位     | 写    |

#### 异常响应规则
- 响应功能码最高位置 1（如 FC03 → 0x83）
- 异常码：01=非法功能，02=非法地址，03=非法数据值

---

### 练习任务清单

**基础任务**
- [ ] 连接本地模拟器（127.0.0.1:502）
- [ ] FC01 读8个线圈，观察返回数据
- [ ] FC03 读10个寄存器，理解 HEX / DEC 转换
- [ ] FC05 写线圈，验证写后读回
- [ ] FC06 写寄存器，观察报文格式



*工业通信练习平台 · 按协议分阶段学习*
