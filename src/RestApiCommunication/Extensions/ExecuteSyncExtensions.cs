using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RestApiCommunication.Extensions;

public static class ExecuteSyncExtensions
{
    public static T RunSync<T>(this Task<T> task) => task.GetAwaiter().GetResult();

    public static void RunSync(this Task task) => task.GetAwaiter().GetResult();
}
