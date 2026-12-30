using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class DownloadRecoveryTests
    {
        private string _dir;
        [TestInitialize]
        public void Setup()
        {
            _dir = Path.Combine(Path.GetTempPath(), "vdl-recovery-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }
        [TestCleanup]
        public void Cleanup() { try { Directory.Delete(_dir, true); } catch { } }

        private sealed class ScriptedHttp : HttpMessageHandler
        {
            public readonly List<long?> Offsets = new List<long?>();
            public Func<int, HttpResponseMessage> Respond;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                long? offset = request.Headers.Range == null ? null : System.Linq.Enumerable.Single(request.Headers.Range.Ranges).From;
                Offsets.Add(offset);
                return Task.FromResult(Respond(Offsets.Count));
            }
        }

        private sealed class BrokenStream : MemoryStream
        {
            private bool _read;
            public BrokenStream() : base(Encoding.ASCII.GetBytes("abc")) { }
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
            {
                if (_read) return Task.FromException<int>(new IOException("The decryption operation failed",
                    new InvalidOperationException("TLS record error")));
                _read = true;
                return base.ReadAsync(buffer, offset, count, ct);
            }
        }

        private static HttpResponseMessage Full(string body) => new HttpResponseMessage(HttpStatusCode.OK)
        { Content = new ByteArrayContent(Encoding.ASCII.GetBytes(body)) };

        private static HttpResponseMessage Partial(string body, long from, long total)
        {
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent)
            { Content = new ByteArrayContent(Encoding.ASCII.GetBytes(body)) };
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, from + body.Length - 1, total);
            return response;
        }

        private static HttpResponseMessage Broken()
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream()) };
            r.Content.Headers.ContentLength = 6;
            return r;
        }

        private static Downloader Fast(HttpClient http) => new Downloader(http, (delay, token) => Task.CompletedTask);
        private string Target => Path.Combine(_dir, "game.zip");
        private const string Url = "https://example.invalid/game.zip";

        [TestMethod]
        public async Task DecryptionFailure_ResumesAndCompletesWithoutRedownloadingPrefix()
        {
            var handler = new ScriptedHttp { Respond = n => n == 1 ? Broken() : Partial("def", 3, 6) };
            using (var http = new HttpClient(handler))
            {
                await Fast(http).DownloadFileAsync(Url, Target, expectedSize: 6);
                CollectionAssert.AreEqual(new long?[] { null, 3 }, handler.Offsets);
                Assert.AreEqual("abcdef", File.ReadAllText(Target));
                Assert.IsFalse(File.Exists(Target + ".part"));
            }
        }

        [TestMethod]
        public async Task PrematureEnd_ResumesMissingBytes()
        {
            var handler = new ScriptedHttp { Respond = n =>
            {
                if (n > 1) return Partial("def", 3, 6);
                var r = Full("abc");
                r.Content.Headers.ContentLength = 6;
                return r;
            } };
            using (var http = new HttpClient(handler))
            {
                await Fast(http).DownloadFileAsync(Url, Target, expectedSize: 6);
                CollectionAssert.AreEqual(new long?[] { null, 3 }, handler.Offsets);
                Assert.AreEqual("abcdef", File.ReadAllText(Target));
            }
        }

        [TestMethod]
        public async Task RejectedRequest_RetainsPartialAndDoesNotRetry()
        {
            File.WriteAllText(Target + ".part", "abc");
            var handler = new ScriptedHttp { Respond = _ => new HttpResponseMessage(HttpStatusCode.Forbidden) };
            using (var http = new HttpClient(handler))
            {
                await Assert.ThrowsExceptionAsync<HttpRequestException>(() => Fast(http).DownloadFileAsync(Url, Target, expectedSize: 6));
                CollectionAssert.AreEqual(new long?[] { 3 }, handler.Offsets);
                Assert.AreEqual("abc", File.ReadAllText(Target + ".part"));
                Assert.IsFalse(File.Exists(Target));
            }
        }

        [TestMethod]
        public async Task IncorrectRange_RefusesToAppend()
        {
            File.WriteAllText(Target + ".part", "abc");
            var handler = new ScriptedHttp { Respond = _ => Partial("cde", 2, 6) };
            using (var http = new HttpClient(handler))
            {
                await Assert.ThrowsExceptionAsync<InvalidDataException>(() => Fast(http).DownloadFileAsync(Url, Target, expectedSize: 6));
                Assert.AreEqual("abc", File.ReadAllText(Target + ".part"));
                Assert.IsFalse(File.Exists(Target));
            }
        }

        [TestMethod]
        public async Task RangeIgnored_RestartsOnlyThatFile()
        {
            File.WriteAllText(Target + ".part", "bad");
            var handler = new ScriptedHttp { Respond = _ => Full("abcdef") };
            using (var http = new HttpClient(handler))
            {
                await Fast(http).DownloadFileAsync(Url, Target, expectedSize: 6);
                CollectionAssert.AreEqual(new long?[] { 3 }, handler.Offsets);
                Assert.AreEqual("abcdef", File.ReadAllText(Target));
            }
        }

        [TestMethod]
        public async Task ExhaustedRetries_LeavesPartialAndExistingDestinationAndShowsInnerError()
        {
            File.WriteAllText(Target, "existing");
            var handler = new ScriptedHttp { Respond = _ => Broken() };
            using (var http = new HttpClient(handler))
            {
                var ex = await Assert.ThrowsExceptionAsync<IOException>(() => Fast(http).DownloadFileAsync(Url, Target, expectedSize: 6));
                Assert.AreEqual(4, handler.Offsets.Count);
                CollectionAssert.AreEqual(new long?[] { null, 3, 3, 3 }, handler.Offsets);
                StringAssert.Contains(ex.Message, "TLS record error");
                StringAssert.Contains(ex.Message, "4 attempts");
                Assert.AreEqual("abc", File.ReadAllText(Target + ".part"));
                Assert.AreEqual("existing", File.ReadAllText(Target));
            }
        }

        [TestMethod]
        public async Task CancelDuringBackoff_StopsWithoutAnotherRequest()
        {
            var handler = new ScriptedHttp { Respond = _ => Broken() };
            using (var cts = new CancellationTokenSource())
            using (var http = new HttpClient(handler))
            {
                var downloader = new Downloader(http, (delay, token) => { cts.Cancel(); return Task.FromCanceled(token); });
                try
                {
                    await downloader.DownloadFileAsync(Url, Target, expectedSize: 6, ct: cts.Token);
                    Assert.Fail("Expected cancellation.");
                }
                catch (OperationCanceledException) { }
                Assert.AreEqual(1, handler.Offsets.Count);
                Assert.AreEqual("abc", File.ReadAllText(Target + ".part"));
            }
        }

        [TestMethod]
        public async Task TransientHttpFailure_RecoversButHonorsRateLimit()
        {
            var handler = new ScriptedHttp { Respond = n => n == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : Full("abcdef") };
            using (var http = new HttpClient(handler))
                await Fast(http).DownloadFileAsync(Url, Target, expectedSize: 6);
            Assert.AreEqual(2, handler.Offsets.Count);
            Assert.AreEqual("abcdef", File.ReadAllText(Target));
            handler = new ScriptedHttp { Respond = _ => new HttpResponseMessage((HttpStatusCode)429) };
            using (var http = new HttpClient(handler))
                await Assert.ThrowsExceptionAsync<HttpRequestException>(() => Fast(http).DownloadFileAsync(Url, Target, expectedSize: 6));
            Assert.AreEqual(1, handler.Offsets.Count);
            Assert.AreEqual("abcdef", File.ReadAllText(Target));
        }
    }
}