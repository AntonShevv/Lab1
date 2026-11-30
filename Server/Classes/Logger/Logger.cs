using Server.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Server.Classes.Logger
{
    public static class Logger
    {
        public static void Log(RequestData requestData, string message)
        {
            Console.WriteLine($"{DateTime.Now} [{ServerConfig.InstanceId}] {requestData.ClientId} {requestData.Operation} → {message}");
        }

    }
}
