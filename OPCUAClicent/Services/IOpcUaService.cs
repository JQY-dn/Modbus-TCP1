using Opc.Ua;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OPCUAClicent.Models;

namespace OPCUAClicent.Services
{
    public interface IOpcUaService
    {
        bool IsConnected { get; }
        event EventHandler<bool>? ConnectionStateChanged;

        Task<bool> ConnectAsync(string endpointUrl, string? userName = null, string? password = null);
        Task DisconnectAsync();

        Task<IList<ReferenceDescription>> BrowseAsync(NodeId? nodeId = null);
        Task<DataValue> ReadNodeAsync(string nodeId);
        Task<bool> WriteNodeAsync(string nodeId, object value);

        Task<uint> CreateSubscriptionAsync(string nodeId, int publishingInterval,
            Action<string, DataValue> onDataChange);
        Task RemoveSubscriptionAsync(uint subscriptionId);

        Task<IList<HistoricalDataModel>> ReadHistoricalAsync(
            string nodeId, DateTime startTime, DateTime endTime);

        Task<List<(string NodeId, DataValue Value)>> ReadMultipleAsync(IList<string> nodeIds);
    }
}
