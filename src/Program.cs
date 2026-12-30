using LinguaBridge;

try
{
    if (args is not ["bridge", .. var command]) return await ChatLauncher.Run(args);
    StandardStreams.KeepPrivate();
    Console.InputEncoding = Console.OutputEncoding = TextFile.Utf8;
    await BridgeCommands.Run(command);
    return 0;
}
catch (Exception error)
{
    StandardStreams.Note(BridgeError.Describe(error));
    return 1;
}
