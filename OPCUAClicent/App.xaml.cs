using OPCUAClicent.Services;
using OPCUAClicent.Views;
using Prism.Ioc;
using System.Windows;

namespace OPCUAClicent
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App
    {
        protected override Window CreateShell()
        {
            return Container.Resolve<MainWindow>();
        }

        protected override void RegisterTypes(IContainerRegistry containerRegistry)
        {
            // 服务注册（单例，整个应用共享一个 OPC UA Session）
            containerRegistry.RegisterSingleton<IOpcUaService, OpcUaService>();

            // View / ViewModel 注册（用于导航）
            

        }
    }
}
