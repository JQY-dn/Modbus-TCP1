using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using Prism.Mvvm;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OPCUAClicent.Models
{
    public class SubscriptionItemModel : BindableBase
    {
        public string NodeId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public uint SubscriptionId { get; set; }

        private string _currentValue = "--";
        public string CurrentValue
        {
            get => _currentValue;
            set => SetProperty(ref _currentValue, value);
        }

        private DateTime _lastUpdate = DateTime.Now;
        public DateTime LastUpdate
        {
            get => _lastUpdate;
            set => SetProperty(ref _lastUpdate, value);
        }

        // 实时曲线数据
        public ObservableCollection<double> Values { get; } = new();
        public ISeries[] Series { get; }

        public SubscriptionItemModel()
        {
            Series = new ISeries[]
            {
                new LineSeries<double>
                {
                    Values = Values,
                    Fill = null,
                    GeometrySize = 0,
                    Stroke = new LiveChartsCore.SkiaSharpView.Painting.SolidColorPaint(
                        new SkiaSharp.SKColor(0, 168, 232), 2)
                }
            };
        }
    }
}
