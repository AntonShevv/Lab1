using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Client
{
    public class RequestData
    {
        public string ClientId { get; set; }
        public string? Operation { get; set; }
        public string? Data { get; set; }
        public string? ClientTime { get; set; }
    }
}
