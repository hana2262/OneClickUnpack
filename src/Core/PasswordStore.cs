using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

namespace OneClickUnpack
{
    internal sealed class PasswordStore
    {
        [DataContract]
        private sealed class Favorite
        {
            [DataMember(IsRequired = true)] public string Password;
            [DataMember(IsRequired = true)] public string Keyword;
        }

        [DataContract]
        private sealed class Library
        {
            [DataMember(IsRequired = true)] public int Version = 2;
            [DataMember(IsRequired = true)] public Dictionary<string, Favorite> Items;
        }

        private readonly string path;
        private readonly DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(Library));
        private Dictionary<string, Favorite> entries = new Dictionary<string, Favorite>();

        public PasswordStore(string path)
        {
            this.path = path;
            if (!File.Exists(path)) return;
            byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try
            {
                using (var source = new MemoryStream(data))
                {
                    // v1 stored an array of key/value pairs. Convert in memory until an explicit edit.
                    if (data.Length > 0 && data[0] == '[')
                    {
                        var old = new DataContractJsonSerializer(typeof(Dictionary<string, string[]>));
                        Import((Dictionary<string, string[]>)old.ReadObject(source));
                        return;
                    }
                    var library = (Library)serializer.ReadObject(source);
                    if (library == null || library.Version != 2 || library.Items == null)
                        throw new InvalidDataException("无法识别密码库版本。");
                    entries = library.Items;
                    foreach (var pair in entries)
                        if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrEmpty(pair.Value?.Password) || pair.Value.Keyword == null)
                            throw new InvalidDataException("密码库条目不完整。");
                }
            }
            finally { Array.Clear(data, 0, data.Length); }
        }

        private void Import(Dictionary<string, string[]> profiles)
        {
            foreach (var profile in profiles)
            {
                var seen = new HashSet<string>();
                int number = 1;
                foreach (var secret in profile.Value)
                {
                    if (string.IsNullOrEmpty(secret) || !seen.Add(secret)) continue;
                    string name = profile.Key;
                    while (entries.ContainsKey(name) || (number > 1 && profiles.ContainsKey(name)))
                        name = $"{profile.Key} ({++number})";
                    entries.Add(name, new Favorite { Password = secret, Keyword = "" });
                }
            }
        }

        public IEnumerable<string> Names => entries.Keys;
        public string Get(string name) => entries.TryGetValue(name, out var item) ? item.Password : null;
        public string Keyword(string name) => entries.TryGetValue(name, out var item) ? item.Keyword : null;

        public string Match(string filename) => Match(filename, out _);

        public string Match(string filename, out bool ambiguous)
        {
            ambiguous = false;
            string match = null, fallback = null;
            foreach (var pair in entries)
            {
                string keyword = pair.Value.Keyword;
                if (keyword == "*") { fallback = pair.Key; continue; }
                if (keyword.Length == 0 || filename.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (match != null)
                {
                    ambiguous = true;
                    return null;
                }
                match = pair.Key;
            }
            return match ?? fallback;
        }

        public void Set(string name, string password, string keyword = "")
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("请填写名称。");
            var next = new Dictionary<string, Favorite>(entries);
            if (password == null) next.Remove(name);
            else
            {
                if (password.Length == 0) throw new ArgumentException("请填写密码。");
                keyword = keyword.Trim();
                foreach (var pair in entries)
                    if (pair.Key != name && keyword.Length > 0 && pair.Value.Keyword.Equals(keyword, StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException(keyword == "*" ? "已有默认密码，请先取消原来的默认设置。" : "这个关键词已被其他条目使用。");
                next[name] = new Favorite { Password = password, Keyword = keyword };
            }
            if (next.Count == 0) File.Delete(path);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + "." + Guid.NewGuid().ToString("N");
                try
                {
                    using (var buffer = new MemoryStream())
                    {
                        serializer.WriteObject(buffer, new Library { Items = next });
                        byte[] data = buffer.ToArray();
                        try { File.WriteAllBytes(temp, ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser)); }
                        finally { Array.Clear(data, 0, data.Length); }
                    }
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            entries = next;
        }
    }
}
