using System.Collections.Specialized;

namespace RestApiCommunication.Serializing.Serializable;

public class FormUrlEncodedSerializable : List<KeyValuePair<string, string>>, ISerializable
{
    public FormUrlEncodedSerializable() : base() { }

    public FormUrlEncodedSerializable(Dictionary<string, string> dictionary)
    {
        foreach (var item in dictionary)
            this.Add(new(item.Key, item.Value));
    }

    public FormUrlEncodedSerializable(NameValueCollection dictionary)
    {
        foreach (var key in dictionary.AllKeys)
            this.Add(new(key, dictionary[key]));
    }

    public string Serialize()
    {
        // RunSync, not .Result — see FormUrlEncodedCustomSerializer for why.
        using var content = new FormUrlEncodedContent(this);
        return content.ReadAsStringAsync().RunSync();
    }
}