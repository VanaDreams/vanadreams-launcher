using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class LoaderTests
    {
        [TestMethod]
        public void Accepts_only_the_servers_major_minor()
        {
            // the server compares major.minor and ignores the patch; newer is refused the same as older
            Assert.IsTrue(Loader.IsSupported(new Version(2, 2, 0)));
            Assert.IsTrue(Loader.IsSupported(new Version(2, 2, 1)));
            Assert.IsTrue(Loader.IsSupported(new Version(2, 2, 9)));
            Assert.IsFalse(Loader.IsSupported(new Version(2, 1, 2)));   // the loader every player had until the live update of 4 Oct 2026
            Assert.IsFalse(Loader.IsSupported(new Version(2, 3, 0)));
            Assert.IsFalse(Loader.IsSupported(new Version(2, 0, 9)));
            Assert.IsFalse(Loader.IsSupported(new Version(3, 1, 0)));
            Assert.IsFalse(Loader.IsSupported(null));
        }

        [TestMethod]
        public void Pinned_tag_is_a_version_the_server_accepts()
        {
            Assert.IsTrue(Loader.Tag.StartsWith("v" + Loader.RequiredMajor + "." + Loader.RequiredMinor + "."), Loader.Tag);
        }

        private sealed class WrongAsset : HttpMessageHandler
        {
            public Uri Url;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Url = request.RequestUri;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(new byte[(int)Loader.AssetSize])
                });
            }
        }

        [TestMethod]
        public async Task PinnedLoaderUsesDirectUrlAndRejectsWrongHashWithoutReplacingInstalledFile()
        {
            var dir = Path.Combine(Path.GetTempPath(), "vdl-" + Guid.NewGuid().ToString("N"));
            var installed = Loader.PathIn(dir);
            Directory.CreateDirectory(Path.GetDirectoryName(installed));
            File.WriteAllText(installed, "previous loader");
            try
            {
                var handler = new WrongAsset();
                using (var http = new HttpClient(handler))
                {
                    await Assert.ThrowsExceptionAsync<IOException>(() =>
                        Loader.InstallAsync(new Downloader(http), Path.Combine(dir, "downloads"), dir, true));
                    Assert.AreEqual(Loader.AssetUrl, handler.Url.AbsoluteUri);
                    Assert.AreEqual("previous loader", File.ReadAllText(installed));
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        [TestMethod]
        public void Installed_is_null_when_there_is_no_loader()
        {
            var dir = Path.Combine(Path.GetTempPath(), "vdl-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Assert.IsNull(Loader.Installed(dir));
                Assert.AreEqual("missing", Loader.Describe(Loader.Installed(dir)));
                Assert.AreEqual(Path.Combine(dir, "bootloader", "xiloader.exe"), Loader.PathIn(dir));
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
