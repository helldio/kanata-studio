using KanataStudio;

try
{
    var startup = LoginStartup.CurrentUser();
    switch (args)
    {
        case ["enable", var binary, var profile]:
            await startup.EnableAsync(binary, profile);
            break;
        case ["disable"]:
            startup.Disable();
            break;
        case ["status"]:
            break;
        default:
            Console.Error.WriteLine("Usage: KanataStudio.Startup enable <kanata-binary> <profile.kbd> | disable | status");
            return 2;
    }
    var status = startup.Inspect();
    Console.WriteLine($"{status.State}  ·  {status.Detail}");
    return status.State == "Misconfigured" ? 1 : 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
