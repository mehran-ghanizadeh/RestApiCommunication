using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RestApiCommunication.Model;

public class RestApiHeaderCollection : List<RestApiHeader>
{
    public List<RestApiHeader> this[string name]
    {
        get => this.Where(header => header.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
    }
}
