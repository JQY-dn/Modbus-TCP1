using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;
using OPCUAClicent.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OPCUAClicent.Services
{
    public class OpcUaService : IOpcUaService
    {
        private Session? _session;
        private ApplicationConfiguration? _appConfig;
        private readonly Dictionary<uint, Subscription> _subscriptions = new();

        public bool IsConnected => _session?.Connected ?? false;
        public event EventHandler<bool>? ConnectionStateChanged;

        public OpcUaService()
        {
            _ = InitConfigAsync();
        }

        private async Task InitConfigAsync()
        {
            _appConfig = new ApplicationConfiguration
            {
                ApplicationName = "PrismOpcUaClient",
                ApplicationType = ApplicationType.Client,
                ApplicationUri = Utils.Format(
                    "urn:{0}:PrismOpcUaClient", System.Net.Dns.GetHostName()),

                SecurityConfiguration = new SecurityConfiguration
                {
                    ApplicationCertificate = new CertificateIdentifier
                    {
                        StoreType = "Directory",
                        StorePath = @"%CommonApplicationData%\OPC Foundation\pki\own",
                        SubjectName = "CN=PrismOpcUaClient, C=CN"
                    },
                    TrustedIssuerCertificates = new CertificateTrustList
                    {
                        StoreType = "Directory",
                        StorePath = @"%CommonApplicationData%\OPC Foundation\pki\issuer"
                    },
                    TrustedPeerCertificates = new CertificateTrustList
                    {
                        StoreType = "Directory",
                        StorePath = @"%CommonApplicationData%\OPC Foundation\pki\trusted"
                    },
                    RejectedCertificateStore = new CertificateTrustList
                    {
                        StoreType = "Directory",
                        StorePath = @"%CommonApplicationData%\OPC Foundation\pki\rejected"
                    },
                    AutoAcceptUntrustedCertificates = true,
                    AddAppCertToTrustedStore = true,
                    RejectSHA1SignedCertificates = false
                },
                TransportConfigurations = new TransportConfigurationCollection(),
                TransportQuotas = new TransportQuotas { OperationTimeout = 15_000 },
                ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = 60_000 }
            };

            await _appConfig.Validate(ApplicationType.Client);

            // ✅ 注册证书验证回调（开发阶段自动接受）
            _appConfig.CertificateValidator.CertificateValidation += (_, e) =>
            {
                e.Accept = true; // 生产环境改为按指纹白名单判断
            };

            // ✅ 让 SDK 自动创建/加载证书，不需要手动调用任何 Create 方法
            // 证书会在第一次 Session.Create() 时由 SDK 自动处理
        }

        public async Task<bool> ConnectAsync(string endpointUrl,
    string? userName = null, string? password = null)
        {
            try
            {
                if (_appConfig == null)
                    await InitConfigAsync();

                // ✅ 1.5.x 正确签名：(ApplicationConfiguration, string, bool)
                var endpointDescription = CoreClientUtils.SelectEndpoint(
                    _appConfig!,
                    endpointUrl,
                    useSecurity: false);

                var endpointConfig = EndpointConfiguration.Create(_appConfig);
                var configuredEndpoint = new ConfiguredEndpoint(
                    null, endpointDescription, endpointConfig);

                IUserIdentity identity = (userName != null && password != null)
                    ? new UserIdentity(userName, System.Text.Encoding.UTF8.GetBytes(password))
                    : new UserIdentity(new AnonymousIdentityToken());

                // ✅ 1.5.x Session.Create 有 8 个参数，第 4 个是 checkDomain (bool)
                _session = await Session.Create(
                    configuration: _appConfig!,
                    endpoint: configuredEndpoint,
                    updateBeforeConnect: false,
                    checkDomain: false,          // ← 新增的第 4 个参数
                    sessionName: "PrismOpcUaClientSession",
                    sessionTimeout: 60_000,
                    identity: identity,
                    preferredLocales: null);

                _session.KeepAlive += OnSessionKeepAlive;
                ConnectionStateChanged?.Invoke(this, true);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[OpcUa] Connect error: {ex.Message}");
                ConnectionStateChanged?.Invoke(this, false);
                return false;
            }
        }

        private void OnSessionKeepAlive(ISession session, KeepAliveEventArgs e)
        {
            if (ServiceResult.IsBad(e.Status))
            {
                ConnectionStateChanged?.Invoke(this, false);
            }
        }

        public async Task DisconnectAsync()
        {
            if (_session == null) return;
            _session.KeepAlive -= OnSessionKeepAlive;
            foreach (var sub in _subscriptions.Values)
                await Task.Run(() => sub.Delete(true));
            _subscriptions.Clear();
            await _session.CloseAsync();
            _session.Dispose();
            _session = null;
            ConnectionStateChanged?.Invoke(this, false);
        }

        public async Task<IList<ReferenceDescription>> BrowseAsync(NodeId? nodeId = null)
        {
            EnsureConnected();
            nodeId ??= ObjectIds.ObjectsFolder;

            return await Task.Run(() =>
            {
                var browser = new Browser(_session)
                {
                    BrowseDirection = BrowseDirection.Forward,
                    ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
                    IncludeSubtypes = true,
                    NodeClassMask = (uint)(NodeClass.Object | NodeClass.Variable),
                    ResultMask = (uint)BrowseResultMask.All
                };
                return browser.Browse(nodeId);
            });
        }

        public async Task<DataValue> ReadNodeAsync(string nodeId)
        {
            EnsureConnected();
            return await Task.Run(() => _session!.ReadValue(new NodeId(nodeId)));
        }

        public async Task<bool> WriteNodeAsync(string nodeId, object value)
        {
            EnsureConnected();
            return await Task.Run(() =>
            {
                var writeValue = new WriteValue
                {
                    NodeId = new NodeId(nodeId),
                    AttributeId = Attributes.Value,
                    Value = new DataValue(new Variant(value))
                };
                var nodesToWrite = new WriteValueCollection { writeValue };
                _session!.Write(null, nodesToWrite,
                    out StatusCodeCollection results,
                    out DiagnosticInfoCollection _);
                return StatusCode.IsGood(results[0]);
            });
        }

        public async Task<uint> CreateSubscriptionAsync(string nodeId,
            int publishingInterval, Action<string, DataValue> onDataChange)
        {
            EnsureConnected();

            var subscription = new Subscription(_session!.DefaultSubscription)
            {
                PublishingInterval = publishingInterval,
                LifetimeCount = 100,
                MaxNotificationsPerPublish = 1000,
                Priority = 0,
                PublishingEnabled = true
            };

            var monitoredItem = new MonitoredItem(subscription.DefaultItem)
            {
                StartNodeId = new NodeId(nodeId),
                AttributeId = Attributes.Value,
                DisplayName = nodeId,
                SamplingInterval = publishingInterval,
                QueueSize = 1,
                DiscardOldest = true
            };

            monitoredItem.Notification += (item, args) =>
            {
                if (args.NotificationValue is MonitoredItemNotification notification)
                    onDataChange(nodeId, notification.Value);
            };

            subscription.AddItem(monitoredItem);
            _session.AddSubscription(subscription);
            await Task.Run(() => subscription.Create());

            _subscriptions[subscription.Id] = subscription;
            return subscription.Id;
        }

        public async Task RemoveSubscriptionAsync(uint subscriptionId)
        {
            if (!_subscriptions.TryGetValue(subscriptionId, out var sub)) return;
            await Task.Run(() => sub.Delete(true));
            _session?.RemoveSubscription(sub);
            _subscriptions.Remove(subscriptionId);
        }

        public async Task<IList<HistoricalDataModel>> ReadHistoricalAsync(
            string nodeId, DateTime startTime, DateTime endTime)
        {
            EnsureConnected();
            return await Task.Run(() =>
            {
                var results = new List<HistoricalDataModel>();
                var details = new ReadRawModifiedDetails
                {
                    StartTime = startTime.ToUniversalTime(),
                    EndTime = endTime.ToUniversalTime(),
                    NumValuesPerNode = 0,
                    IsReadModified = false,
                    ReturnBounds = false
                };

                var nodesToRead = new HistoryReadValueIdCollection
                {
                    new HistoryReadValueId { NodeId = new NodeId(nodeId) }
                };

                _session!.HistoryRead(
                    null,
                    new ExtensionObject(details),
                    TimestampsToReturn.Both,
                    false,
                    nodesToRead,
                    out HistoryReadResultCollection histResults,
                    out _);

                if (histResults?.Count > 0)
                {
                    var data = ExtensionObject.ToEncodeable(histResults[0].HistoryData)
                        as HistoryData;
                    if (data != null)
                    {
                        foreach (var dv in data.DataValues)
                        {
                            results.Add(new HistoricalDataModel
                            {
                                Timestamp = dv.SourceTimestamp.ToLocalTime(),
                                Value = dv.Value?.ToString() ?? "null",
                                StatusCode = dv.StatusCode.ToString()
                            });
                        }
                    }
                }
                return results;
            });
        }

        public async Task<List<(string NodeId, DataValue Value)>> ReadMultipleAsync(
            IList<string> nodeIds)
        {
            EnsureConnected();
            return await Task.Run(() =>
            {
                var nodesToRead = new ReadValueIdCollection(nodeIds.Select(id =>
                    new ReadValueId
                    {
                        NodeId = new NodeId(id),
                        AttributeId = Attributes.Value
                    }));

                _session!.Read(null, 0, TimestampsToReturn.Both, nodesToRead,
                    out DataValueCollection results, out _);

                return nodeIds.Zip(results, (id, val) => (id, val)).ToList();
            });
        }

        private void EnsureConnected()
        {
            if (!IsConnected)
                throw new InvalidOperationException("OPC UA 客户端未连接，请先建立连接。");
        }
    }
}
