using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Media;

namespace Modbus_TCP.Model
{
    public class LogEntry
    {
        public string Text { get; set; }
        public SolidColorBrush Color { get; set; }
        public override string ToString() => Text;
    }
}
