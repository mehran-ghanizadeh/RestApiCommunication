using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RestApiCommunication.Model.Authentication;

public class RestApiAccessToken
{
    public string Token { get; set; }
    public TimeSpan? Expiration { get; set; }

    public bool HasValue => !(string.IsNullOrEmpty(Token) || string.IsNullOrWhiteSpace(Token));
}
