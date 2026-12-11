using System;
using System.IO;

using NUnit.Framework;
using ResortEmpire.Waves;

namespace ResortEmpire.EditModeTests
{
    public sealed class ProgressFileTests
    {
        [Serializable]
        private sealed class Save
        {
            public int Wave;
        }


        private string _directory;


        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "ResortSaveTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }


        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_directory, recursive: true);
        }


        [Test]
        public void LoadsNewestCommittedSnapshotAndIgnoresIncompleteWrite()
        {
            ProgressFile file = new(_directory);
            Assert.That(file.TryWrite(new Save { Wave = 1 }), Is.True);
            Assert.That(file.TryWrite(new Save { Wave = 2 }), Is.True);
            File.WriteAllText(Path.Combine(_directory, "progress-0.json.tmp"), "{unfinished");

            Save snapshot = new ProgressFile(_directory).Load<Save>(candidate => candidate.Wave > 0);

            Assert.That(snapshot?.Wave, Is.EqualTo(2));
        }


        [Test]
        public void FallsBackWhenNewestSnapshotIsUnreadableOrIncompatible()
        {
            ProgressFile file = new(_directory);
            Assert.That(file.TryWrite(new Save { Wave = 2 }), Is.True);
            Assert.That(file.TryWrite(new Save { Wave = 3 }), Is.True);

            Save incompatible = new ProgressFile(_directory).Load<Save>(candidate => candidate.Wave < 3);
            Assert.That(incompatible?.Wave, Is.EqualTo(2));

            File.WriteAllText(Path.Combine(_directory, "progress-1.json"), "{invalid");
            Save corrupted = new ProgressFile(_directory).Load<Save>(candidate => true);
            Assert.That(corrupted?.Wave, Is.EqualTo(2));
        }
    }
}
