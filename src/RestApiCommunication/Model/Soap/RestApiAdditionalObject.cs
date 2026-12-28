using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RestApiCommunication.Model.Soap;
public class RestApiRequestSoapBodyExtObject(string nameSpacePrefix, dynamic extObject)
{
    public string NameSpacePrefix { get; set; } = nameSpacePrefix;
    public dynamic ExtObject { get; set; } = extObject;
}
