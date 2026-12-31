[assembly: DiscoverInternals]
[assembly: DoNotParallelize] // The program keeps its settings in one file, and so do the tests.

namespace LinguaBridge;

/// <summary>Gives the program a home folder of its own, so that no test touches real settings, chats or translations.</summary>
[TestClass]
internal sealed class TestHome
{
    static string folder = "";

    internal static FakeModel Model { get; private set; } = null!;

    [AssemblyInitialize]
    public static void Create(TestContext _)
    {
        folder = Directory.CreateTempSubdirectory("LinguaBridge-tests-").FullName;
        // The program reads them only once. Until here, nothing of it may have been used.
        Environment.SetEnvironmentVariable("LINGUABRIDGE_HOME", folder);
        Environment.SetEnvironmentVariable("T3CODE_HOME", Path.Combine(folder, "t3"));
        if (!LocalPath.IsNamed(Install.Home, Path.GetFileName(folder))) throw new InvalidOperationException("The tests would use a real installation: " + Install.Home);
        Model = new FakeModel();
    }

    [AssemblyCleanup]
    public static void Delete()
    {
        Model.Dispose();
        try { TextFile.Retry(() => Directory.Delete(folder, recursive: true)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* A virus scanner may still look at a file. */ }
    }
}
