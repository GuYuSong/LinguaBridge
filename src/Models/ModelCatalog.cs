namespace LinguaBridge;

/// <summary>The models known on this computer. Those of providers come from <see cref="ProviderCatalog"/>.</summary>
internal static class ModelCatalog
{
    internal static List<ModelProfile> List(Options options) =>
        options.TranslationModels.Prepend(ModelProfile.Default).Append(ModelProfile.Current(options)).Concat(InModelsFolder())
            .DistinctBy(model => model.Id).ToList();

    internal static ModelProfile Find(Options options, string id) =>
        List(options).FirstOrDefault(model => model.Id == id) ?? throw new BridgeError("模型已移除或列表已更新，请刷新后再选");

    static IEnumerable<ModelProfile> InModelsFolder()
    {
        var folder = new DirectoryInfo(Install.Models);
        if (!folder.Exists || folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) return [];
        return folder.EnumerateFiles("*.gguf", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System
            })
            .OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase).Take(150)
            .Select(file => ModelProfile.Local(file.FullName));
    }
}
