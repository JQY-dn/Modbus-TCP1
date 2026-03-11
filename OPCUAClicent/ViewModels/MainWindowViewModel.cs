using OPCUAClicent.Events;
using OPCUAClicent.Services;
using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Regions;
using System.Windows;

namespace OPCUAClicent.ViewModels
{
    public class MainWindowViewModel : BindableBase
    {
        private string _title = "Prism Application";
        public string Title
        {
            get { return _title; }
            set { SetProperty(ref _title, value); }
        }

        

        private readonly IOpcUaService _opcService;
        private readonly IRegionManager _regionManager;
        private readonly IEventAggregator _ea;

        // ── 连接状态 ──────────────────────────────────────────
        private string _endpointUrl = "opc.tcp://localhost:4840";
        public string EndpointUrl
        {
            get => _endpointUrl;
            set => SetProperty(ref _endpointUrl, value);
        }

        private bool _isConnected;
        public bool IsConnected
        {
            get => _isConnected;
            set
            {
                SetProperty(ref _isConnected, value);
                ConnectCommand.RaiseCanExecuteChanged();
                DisconnectCommand.RaiseCanExecuteChanged();
                RaisePropertyChanged(nameof(ConnectionIcon));
                RaisePropertyChanged(nameof(ConnectionBrush));
            }
        }

        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                SetProperty(ref _isBusy, value);
                ConnectCommand.RaiseCanExecuteChanged();
            }
        }

        private string _statusMessage = "就绪";
        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        public string ConnectionIcon => IsConnected ? "Link" : "LinkOff";
        public string ConnectionBrush => IsConnected ? "#00E676" : "#FF5252";

        // ── 导航选项卡 ────────────────────────────────────────
        private int _selectedTabIndex;
        public int SelectedTabIndex
        {
            get => _selectedTabIndex;
            set
            {
                SetProperty(ref _selectedTabIndex, value);
                NavigateToTab(value);
            }
        }

        // ── Commands ──────────────────────────────────────────
        public DelegateCommand ConnectCommand { get; }
        public DelegateCommand DisconnectCommand { get; }

        public MainWindowViewModel(
            IOpcUaService opcService,
            IRegionManager regionManager,
            IEventAggregator ea)
        {
            _opcService = opcService;
            _regionManager = regionManager;
            _ea = ea;

            ConnectCommand = new DelegateCommand(OnConnect,
                () => !IsConnected && !IsBusy);
            DisconnectCommand = new DelegateCommand(OnDisconnect,
                () => IsConnected && !IsBusy);

            _ea.GetEvent<StatusMessageEvent>().Subscribe(msg => StatusMessage = msg);

            _opcService.ConnectionStateChanged += (_, connected) =>
            {
                Application.Current.Dispatcher.Invoke(() =>
                {
                    IsConnected = connected;
                    StatusMessage = connected ? $"已连接至 {EndpointUrl}" : "连接已断开";
                    _ea.GetEvent<ConnectionChangedEvent>().Publish(connected);
                });
            };
        }

        private async void OnConnect()
        {
            IsBusy = true;
            StatusMessage = "正在连接...";
            var ok = await _opcService.ConnectAsync(EndpointUrl);
            IsBusy = false;
            if (!ok)
            {
                StatusMessage = "连接失败，请检查地址或服务器状态";
                MessageBox.Show("无法连接到 OPC UA 服务器，请检查端点地址。",
                    "连接失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void OnDisconnect()
        {
            IsBusy = true;
            await _opcService.DisconnectAsync();
            IsBusy = false;
        }

        private void NavigateToTab(int index)
        {
            var views = new[]
            {
                //nameof(Views.NodeBrowserView),
                //nameof(Views.DataReadWriteView),
                //nameof(Views.SubscriptionView),
                //nameof(Views.HistoricalView),
                nameof(Views.DashboardView)
            };
            if (index >= 0 && index < views.Length)
                _regionManager.RequestNavigate("ContentRegion", views[index]);
        }
    }
}
