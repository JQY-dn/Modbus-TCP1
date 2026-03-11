using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OPCUAClicent.Models
{
    public class HistoricalDataModel
    {
        public DateTime Timestamp { get; set; }
        public string Value { get; set; } = string.Empty;
        public string StatusCode { get; set; } = string.Empty;
    }
}
