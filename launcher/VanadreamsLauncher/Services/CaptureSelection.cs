using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Vanadreams.Services
{
    // A local receipt is evidence of a successful send, not proof of server contents.
    public sealed class CaptureSelection
    {
        private string _user, _name, _fingerprint, _url;
        public static string[] Accounts(IEnumerable<Profile> profiles, Func<string, string> userFor) =>
            profiles.Where(p => !p.IsExample && p.IsVanadreams)
                .Select(p => userFor(p.Id)).Where(u => !string.IsNullOrWhiteSpace(u))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(u => u, StringComparer.OrdinalIgnoreCase).ToArray();

        public void Record(string user, string name, string fingerprint, string url)
        {
            _user = user;
            _name = name;
            _fingerprint = fingerprint;
            _url = url;
        }

        public bool CanImport(string user, string name, string fingerprint, string url) =>
            !string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(fingerprint) &&
            _user == user && _name == name && _fingerprint == fingerprint && _url == url;

        public static FileStream ReadLock(string path) =>
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }
}
