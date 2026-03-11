using Prism.Mvvm;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OPCUAClicent.Models
{
    public class OpcNodeModel : BindableBase
    {
        public string NodeId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string NodeClass { get; set; } = string.Empty;
        public string DataType { get; set; } = string.Empty;
        public bool IsVariable { get; set; }

        private bool _isExpanded;
        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetProperty(ref _isExpanded, value);
        }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public ObservableCollection<OpcNodeModel> Children { get; } = new();
        public bool HasDummyChild => Children.Count == 1 && Children[0].NodeId == "__DUMMY__";

        public static OpcNodeModel CreateDummy() => new() { NodeId = "__DUMMY__" };
    }
}
