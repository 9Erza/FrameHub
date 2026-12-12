using FrameHub.Core.Models.Library;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Library;
using FrameHub.Core.Services.SessionOptimization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>A file whose content was destroyed must not cost the user the good .bak copy.</summary>
[TestClass]
public sealed class DamagedStoreRecoveryTests
{
    private string _directory = null!;
    private string _filePath = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "FrameHub.DamagedStoreTests", Guid.NewGuid().ToString("N"));
        _filePath = Path.Combine(_directory, "store.json");
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    [TestMethod]
    public void Library_DamagedFile_IsRestoredFromItsBackupAndKeptAside()
    {
        var library = new LibraryService(_filePath);
        library.SaveItems([Item("First")]);
        library.SaveItems([Item("Second")]);
        byte[] damaged = new byte[64];
        File.WriteAllBytes(_filePath, damaged);

        List<LibraryItem> items = library.LoadItems();
        library.SaveItems(items);

        Assert.AreEqual("First", items.Single().DisplayName);
        CollectionAssert.AreEqual(damaged, File.ReadAllBytes(_filePath + ".corrupt"));
        StringAssert.Contains(File.ReadAllText(_filePath + ".bak"), "First");
    }

    [TestMethod]
    public void SessionSettings_EmptyFile_FallsBackToTheBackup()
    {
        var service = new SessionOptimizationSettingsService(_filePath);
        service.Save(new() { AutoModeEnabled = true });
        service.Save(new() { AutoModeEnabled = true });
        File.WriteAllText(_filePath, string.Empty);

        Assert.IsTrue(service.Load().AutoModeEnabled);
    }

    [TestMethod]
    public void Settings_DamagedFile_FallsBackToTheBackup()
    {
        var service = new SettingsService(_filePath);
        service.Save(new() { Language = "pl" });
        service.Save(new() { Language = "pl" });
        File.WriteAllText(_filePath, "{ \"Language\": ");

        Assert.AreEqual("pl", service.LoadSettings().Language);
    }

    [TestMethod]
    public void DamagedFileWithoutAUsableBackup_IsKeptAside()
    {
        var library = new LibraryService(_filePath);
        Directory.CreateDirectory(_directory);
        File.WriteAllText(_filePath, "not json");

        Assert.AreEqual(0, library.LoadItems().Count);
        Assert.AreEqual("not json", File.ReadAllText(_filePath + ".corrupt"));
    }

    private static LibraryItem Item(string name) => new() { Id = name, DisplayName = name, ExecutablePath = $@"C:\Games\{name}\{name}.exe" };
}
