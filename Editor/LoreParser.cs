using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BlockbusterAndy.VersionControl
{
    /// <summary>One changed path, as lore status reports it.</summary>
    internal sealed class LoreFile
    {
        public string Path;
        public string Action; // add, keep (= modified), delete, move, copy
        public bool IsDirectory;
        public bool Staged;
        public long Size;
    }

    internal sealed class LoreStatus
    {
        public string Branch = string.Empty;
        public long LocalNumber;
        public long RemoteNumber;
        public bool RemoteAvailable;
        public bool LocalAhead;
        public bool RemoteAhead;
        public readonly List<LoreFile> Files = new List<LoreFile>();
    }

    internal sealed class LoreRevision
    {
        public string Id;
        public string Parent; // null for the first revision
        public long Number;
        public string Message = string.Empty;
        public DateTime Date;
    }

    /// <summary>Turns the event lines of lore --json into plain data. No Unity calls, so tests can feed it text.</summary>
    internal static class LoreParser
    {
        public static LoreStatus ParseStatus(string output)
        {
            var status = new LoreStatus();
            foreach ((string tag, JToken data) in Events(output))
            {
                if (tag == "repositoryStatusRevision")
                {
                    status.Branch = (string)data["branchName"];
                    status.LocalNumber = (long)data["revisionLocalNumber"];
                    status.RemoteNumber = (long)data["revisionRemoteNumber"];
                    status.RemoteAvailable = (int)data["remoteAvailable"] != 0;
                    status.LocalAhead = (int)data["isLocalAhead"] != 0;
                    status.RemoteAhead = (int)data["isRemoteAhead"] != 0;
                }
                else if (tag == "repositoryStatusFile")
                {
                    status.Files.Add(new LoreFile
                    {
                        Path = (string)data["path"],
                        Action = (string)data["action"],
                        IsDirectory = (string)data["type"] == "directory",
                        Staged = (bool)data["flagStaged"],
                        Size = (long)data["size"],
                    });
                }
            }

            return status;
        }

        public static List<LoreRevision> ParseHistory(string output)
        {
            var revisions = new List<LoreRevision>();
            LoreRevision current = null;
            foreach ((string tag, JToken data) in Events(output))
            {
                if (tag == "revisionHistoryEntry")
                {
                    string parent = (string)data["parent"]?[0];
                    current = new LoreRevision
                    {
                        Id = (string)data["revision"],
                        Number = (long)data["revisionNumber"],
                        Parent = string.IsNullOrEmpty(parent) || parent.Trim('0').Length == 0 ? null : parent,
                    };
                    revisions.Add(current);
                }
                else if (tag == "metadata" && current != null)
                {
                    string key = (string)data["key"];
                    JToken value = data["value"]?["data"];
                    if (key == "message") current.Message = (string)value ?? string.Empty;
                    else if (key == "timestamp") current.Date = DateTimeOffset.FromUnixTimeMilliseconds((long)value).LocalDateTime;
                }
            }

            return revisions;
        }

        /// <summary>The files a revision changed, from lore revision info --delta.</summary>
        public static List<LoreFile> ParseDelta(string output)
        {
            var files = new List<LoreFile>();
            foreach ((string tag, JToken data) in Events(output))
            {
                if (tag != "revisionInfoDelta") continue;
                string action = (string)data["action"];
                bool isFile = (bool)data["flagFile"];
                if (action == "keep" && !(isFile && (bool)data["flagModify"])) continue; // a folder above the change
                files.Add(new LoreFile { Path = (string)data["path"], Action = action, IsDirectory = !isFile, Size = (long)data["size"] });
            }

            return files;
        }

        public static string ParseDiff(string output)
        {
            var patches = new List<string>();
            foreach ((string tag, JToken data) in Events(output))
                if (tag == "fileDiff") patches.Add((string)data["patch"]);
            return string.Join("\n", patches);
        }

        public static string ParseError(string output)
        {
            foreach ((string tag, JToken data) in Events(output))
                if (tag == "complete") return (string)data["error"]?["message"];
            return null;
        }

        static IEnumerable<(string tag, JToken data)> Events(string output)
        {
            foreach (string line in output.Split('\n'))
            {
                if (!line.StartsWith("{", StringComparison.Ordinal)) continue;
                JObject parsed;
                try
                {
                    parsed = JObject.Parse(line);
                }
                catch (JsonException)
                {
                    continue; // half a line, from a command that was killed
                }

                JToken data = parsed["data"];
                if (data != null) yield return ((string)parsed["tagName"], data);
            }
        }
    }
}
