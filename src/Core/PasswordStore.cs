using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

namespace OneClickUnpack
{
    internal sealed class PasswordStore
    {
        private readonly string path;
        private readonly DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(Dictionary<string, string[]>));
        private readonly Dictionary<string, string[]> profiles = new Dictionary<string, string[]>();

        public PasswordStore(string path)
        {
            this.path = path;
            if (!File.Exists(path)) return;
            byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try
            {
                using (var source = new MemoryStream(data))
                    profiles = (Dictionary<string, string[]>)serializer.ReadObject(source);
            }
            finally { Array.Clear(data, 0, data.Length); }
        }

        public IEnumerable<string> Names => profiles.Keys;
        public string[] Get(string name) => profiles.TryGetValue(name, out var values) ? (string[])values.Clone() : null;

        public void Set(string name, string[] passwords)
        {
            var next = new Dictionary<string, string[]>(profiles);
            if (passwords == null) next.Remove(name);
            else next[name] = (string[])passwords.Clone();

            if (next.Count == 0) File.Delete(path);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + "." + Guid.NewGuid().ToString("N");
                try
                {
                    using (var buffer = new MemoryStream())
                    {
                        serializer.WriteObject(buffer, next);
                        byte[] data = buffer.ToArray();
                        try { File.WriteAllBytes(temp, ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser)); }
                        finally { Array.Clear(data, 0, data.Length); }
                    }
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            if (passwords == null) profiles.Remove(name);
            else profiles[name] = next[name];
        }
    }
}
