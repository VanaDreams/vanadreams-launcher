using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class CaptureSelectionTests
    {
        private static Profile Make(string id, string server, string extra = "") =>
            new Profile { Path = id + ".ini", Command = new LoaderCommand { Server = server, Extra = extra } };

        [TestMethod]
        public void OtherServerRetailAndExamplesCannotSupplyTheCaptureDestination()
        {
            var profiles = new[] { Make("Classic", "realm.example"), Make("retail", LoaderCommand.VanadreamsServer, "/game x"),
                Make("example_1", LoaderCommand.VanadreamsServer) };
            Assert.AreEqual(0, CaptureSelection.Accounts(profiles, id => id).Length);
        }

        [TestMethod]
        public void MultipleLoginsStayDistinctAndAlternateAddressesAreEligible()
        {
            var profiles = new[] { Make("first", LoaderCommand.VanadreamsServer), Make("duplicate", LoaderCommand.VanadreamsServer),
                Make("second", LoaderCommand.Tailscale), Make("blank", LoaderCommand.VanadreamsServer) };
            CollectionAssert.AreEqual(new[] { "first", "second" },
                CaptureSelection.Accounts(profiles, id => id == "blank" ? null : id == "duplicate" ? "FIRST" : id));
        }

        [TestMethod]
        public void ImportRequiresSuccessfulSendForExactFileLoginCharacterAndEndpoint()
        {
            var selection = new CaptureSelection();
            Assert.IsFalse(selection.CanImport("user", "Player", "A", "site"));
            selection.Record("user", "Player", "A", "site");
            Assert.IsTrue(selection.CanImport("user", "Player", "A", "site"));
            Assert.IsFalse(selection.CanImport("other", "Player", "A", "site"));
            Assert.IsFalse(selection.CanImport("user", "Other", "A", "site"));
            Assert.IsFalse(selection.CanImport("user", "Player", "B", "site"));
            Assert.IsFalse(selection.CanImport("user", "Player", "A", "another"));
            selection.Record(null, null, null, null);
            Assert.IsFalse(selection.CanImport("user", "Player", "A", "site"));
        }
    }
}
