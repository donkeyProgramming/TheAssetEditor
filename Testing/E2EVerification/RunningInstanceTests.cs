using AssetEditor.Services;

namespace E2EVerification
{
    // Opening a file from Windows while AssetEditor is running. The test run is one exe, so it plays both copies.
    [NonParallelizable]
    public class RunningInstanceTests
    {
        [Test]
        public void HandOver_NoCopyRunning_IsRefused()
        {
            Assert.That(RunningInstance.HandOver(@"C:\Mods\mymod\mymod.aeproj"), Is.False);
        }

        [Test]
        public void HandOver_CopyRunning_OpensTheFileThere()
        {
            using var runningInstance = new RunningInstance();
            var opened = new List<string>();
            runningInstance.StartOpening(opened.Add);
            runningInstance.Start();

            var isHandedOver = RunningInstance.HandOver(@"C:\Mods\mymod\mymod.aeproj");

            Assert.That(isHandedOver, Is.True);
            Assert.That(opened, Is.EqualTo(new[] { @"C:\Mods\mymod\mymod.aeproj" }));
        }

        [Test]
        public void HandOver_CopyStillStarting_OpensTheFileOnceStarted()
        {
            using var runningInstance = new RunningInstance();
            runningInstance.Start();

            var isHandedOver = RunningInstance.HandOver(@"C:\Mods\mymod\mymod.aeproj");
            var opened = new List<string>();
            runningInstance.StartOpening(opened.Add);

            Assert.That(isHandedOver, Is.True);
            Assert.That(opened, Is.EqualTo(new[] { @"C:\Mods\mymod\mymod.aeproj" }));
        }

        [Test]
        public void HandOver_RunningCopyClosed_IsRefused()
        {
            var runningInstance = new RunningInstance();
            runningInstance.Start();
            runningInstance.Dispose();

            Assert.That(RunningInstance.HandOver(@"C:\Mods\mymod\mymod.aeproj"), Is.False);
        }
    }
}
