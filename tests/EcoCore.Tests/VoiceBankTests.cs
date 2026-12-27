using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace EcoCore.Tests
{
    /// <summary>Integrity of the generated es_ES voice bank (audio/voices_es_es/voices_manifest.json).</summary>
    public class VoiceBankTests
    {
        private static string FindRepoFile(string relative)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 10 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, relative);
                if (File.Exists(candidate)) return candidate;
                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent != null ? parent.FullName : null;
            }
            return null;
        }

        private static string MiniJson(string json, string key, int start)
        {
            string token = "\"" + key + "\"";
            int i = json.IndexOf(token, start, StringComparison.Ordinal);
            if (i < 0) return null;
            i = json.IndexOf(':', i + token.Length);
            if (i < 0) return null;
            i++;
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t' || json[i] == '\n' || json[i] == '\r')) i++;
            if (i >= json.Length) return null;
            if (json[i] == '"')
            {
                int end = json.IndexOf('"', i + 1);
                return json.Substring(i + 1, end - i - 1);
            }
            int e = i;
            while (e < json.Length && ",}\r\n \t".IndexOf(json[e]) < 0) e++;
            return json.Substring(i, e - i);
        }

        [Fact]
        public void Manifest_Has210Entries_ValidHashes_AndAllRoles()
        {
            string manifestPath = FindRepoFile(Path.Combine("audio", "voices_es_es", "voices_manifest.json"));
            Assert.False(manifestPath == null, "voices_manifest.json not found from test base directory");
            string dir = Path.GetDirectoryName(manifestPath);
            string json = File.ReadAllText(manifestPath, Encoding.UTF8);
            Assert.Contains("\"phrases\": 210", json);
            Assert.Contains("\"generated\": 210", json);
            Assert.Contains("\"failed\": 0", json);
            List<string> files = new List<string>();
            List<string> speakerIds = new List<string>();
            Dictionary<string, int> byService = new Dictionary<string, int>();
            int pos = 0;
            while (true)
            {
                int idx = json.IndexOf("\"file\":", pos, StringComparison.Ordinal);
                if (idx < 0) break;
                string file = MiniJson(json, "file", idx);
                string sha = MiniJson(json, "sha256", idx);
                string svc = MiniJson(json, "service", idx);
                string spk = MiniJson(json, "speaker_id", idx);
                Assert.False(string.IsNullOrEmpty(file));
                string path = Path.Combine(dir, file);
                Assert.True(File.Exists(path), "missing wav: " + file);
                using (SHA256 s = SHA256.Create())
                {
                    byte[] h = s.ComputeHash(File.ReadAllBytes(path));
                    StringBuilder sb = new StringBuilder();
                    foreach (byte b in h) sb.Append(b.ToString("x2"));
                    Assert.Equal(sha, sb.ToString());
                }
                files.Add(file);
                speakerIds.Add(spk);
                int c; byService.TryGetValue(svc, out c); byService[svc] = c + 1;
                pos = idx + 8;
            }
            Assert.Equal(210, files.Count);
            Assert.Equal(21, new HashSet<string>(speakerIds).Count);
            Assert.Equal(49, byService["police"]);
            Assert.Equal(35, byService["fire"]);
            Assert.Equal(49, byService["ems"]);
            Assert.Equal(42, byService["forensics"]);
            Assert.Equal(35, byService["tow"]);
        }
    }
}
