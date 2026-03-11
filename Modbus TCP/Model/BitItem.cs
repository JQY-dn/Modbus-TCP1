using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Media;

namespace Modbus_TCP.Model
{
    public class BitItem
    {
        public string Address { get; set; }
        public string Value { get; set; }
        public SolidColorBrush Background { get; set; }
        public SolidColorBrush TextColor { get; set; }
    }
}
