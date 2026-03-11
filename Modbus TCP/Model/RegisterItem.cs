using System;
using System.Collections.Generic;
using System.Text;

namespace Modbus_TCP.Model
{
    public class RegisterItem
    {
        public string AddressLabel { get; set; }
        public string DecValue { get; set; }
        public string HexValue { get; set; }
        public string BinPreview { get; set; }
    }
}
