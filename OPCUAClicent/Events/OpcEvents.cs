using OPCUAClicent.Models;
using Prism.Events;


namespace OPCUAClicent.Events
{
    /// <summary>连接状态变化：true=已连接，false=已断开</summary>
    public class ConnectionChangedEvent : PubSubEvent<bool> { }

    /// <summary>节点树中选中某个节点</summary>
    public class NodeSelectedEvent : PubSubEvent<OpcNodeModel> { }

    /// <summary>请求将某节点加入订阅</summary>
    public class AddToSubscriptionEvent : PubSubEvent<OpcNodeModel> { }

    /// <summary>全局状态栏消息</summary>
    public class StatusMessageEvent : PubSubEvent<string> { }
}
