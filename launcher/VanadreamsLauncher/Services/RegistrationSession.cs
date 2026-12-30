using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Security.Principal;
using System.Windows;
using Microsoft.Win32;

namespace Vanadreams.Services
{
    /// <summary>
    /// The elevated launcher instance owns the original values until the last game exits.
    /// The unelevated UI starts Ashita. Closing the UI also closes the pipe, so auto-close
    /// and a failed launch both release the switch without a second UAC prompt.
    /// </summary>
    public sealed class RegistrationSession : IDisposable
    {
        private readonly NamedPipeServerStream pipe;
        private RegistrationSession(NamedPipeServerStream pipe) { this.pipe = pipe; }
        public void Dispose() => pipe.Dispose();

        private static bool Matches(string root, int lang)
        {
            using (var classes = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Registry32))
                return RegistrationChanges.RequiredClassesMatch(classes, root, lang) &&
                       RetailClientIsolation.RegistrationMatches(GameRegistration.Read(lang, exactVendor: true), root);
        }

        public static RegistrationSession Begin(string root, int lang, string loader, bool restore)
        {
            if (root == null || Matches(root, lang)) return null;
            if (RetailClientIsolation.GameProcessActive()) throw new InvalidOperationException(RetailClientIsolation.CloseGames);
            if (!restore)
            {
                if (!ClientInstall.RunRegister(root, App.State.Settings.DownloadsFolder, lang) || !Matches(root, lang))
                    throw new InvalidOperationException("Windows could not switch game copies. Check the installation and try again.");
                return null;
            }

            var name = "Vanadreams-" + Guid.NewGuid().ToString("N");
            var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            try
            {
                var connected = pipe.WaitForConnectionAsync();
                var info = new ProcessStartInfo(SelfInstall.CurrentExe, "--registration-session " + name)
                    { UseShellExecute = true, Verb = "runas" };
                using (var helper = Process.Start(info))
                {
                    if (!connected.Wait(TimeSpan.FromSeconds(15)))
                        throw new IOException("The game registration helper did not connect.");
                }
                using (var writer = new BinaryWriter(pipe, System.Text.Encoding.UTF8, true))
                {
                    writer.Write(Path.GetFullPath(root));
                    writer.Write(lang);
                    writer.Write(loader ?? "");
                }
                var response = new byte[1];
                var ready = pipe.ReadAsync(response, 0, 1);
                if (!ready.Wait(TimeSpan.FromSeconds(30)) || ready.Result != 1 || response[0] != 1 || !Matches(root, lang))
                    throw new InvalidOperationException("Windows could not switch game copies. Check the installation and try again.");
                return new RegistrationSession(pipe);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                pipe.Dispose();
                throw new InvalidOperationException("Windows needs permission to switch game copies. Press Play again and choose Yes.");
            }
            catch
            {
                pipe.Dispose();
                throw;
            }
        }

        public static int Run(string[] args)
        {
            if (args.Length != 2 || !args[1].StartsWith("Vanadreams-", StringComparison.Ordinal) ||
                !Guid.TryParseExact(args[1].Substring("Vanadreams-".Length), "N", out _)) return 1;
            try
            {
                using (var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.InOut,
                    PipeOptions.None, TokenImpersonationLevel.Identification))
                using (var gate = new Mutex(false, @"Global\VanadreamsGameRegistration"))
                {
                    pipe.Connect(10000);
                    using (var reader = new BinaryReader(pipe))
                    {
                        var root = reader.ReadString();
                        var lang = reader.ReadInt32();
                        var loader = reader.ReadString();
                        if (lang < 0 || lang > 2 || !Path.IsPathRooted(root) || !GameRegistration.HasGame(root))
                            throw new InvalidOperationException("The game folder is incomplete.");
                        if (!gate.WaitOne(0)) throw new InvalidOperationException(RetailClientIsolation.CloseGames);
                        try
                        {
                            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                                RunSwitch(machine, root, lang, pipe, () => Matches(root, lang),
                                    () => RetailClientIsolation.GameProcessActive() || PlayCheck.RunningIds(loader).Count > 0);
                        }
                        finally { gate.ReleaseMutex(); }
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "VanaDreams game registration", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        public static void RunSwitch(RegistryKey machine, string root, int lang, Stream connection,
            Func<bool> matches, Func<bool> busy)
        {
            if (busy()) throw new InvalidOperationException(RetailClientIsolation.CloseGames);
            using (var changes = new RegistrationChanges(machine, root, lang))
            {
                changes.Apply();
                if (!matches()) throw new InvalidOperationException("Windows still points to different game files.");
                connection.WriteByte(1);
                // The UI holds the connection until the loader opens or fails. Auto-close
                // and unexpected UI exit both disconnect it. Other game windows can outlive it.
                try { connection.ReadByte(); }
                catch (IOException) { }
                while (busy()) Thread.Sleep(1000);
            }
        }
    }
}
