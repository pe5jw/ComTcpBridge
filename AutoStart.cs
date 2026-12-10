using System.Diagnostics;
using System.Security.Principal;
using System.Text;

namespace ComTcpBridge;

/// <summary>Start at logon via Task Scheduler (highest privileges, no UAC prompt, no 72-hour execution limit).</summary>
static class AutoStart
{
    const string TaskName = "ComTcpBridge";

    static int Schtasks(string args)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return p.ExitCode;
    }

    public static bool IsEnabled() => Schtasks($"/Query /TN {TaskName}") == 0;

    public static void Set(bool enable)
    {
        if (enable == IsEnabled()) return;
        if (!enable) { Schtasks($"/Delete /TN {TaskName} /F"); return; }

        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Program path unknown");
        var user = WindowsIdentity.GetCurrent().Name;
        string Esc(string s) => System.Security.SecurityElement.Escape(s) ?? s;

        var xml = $"""
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{Esc(user)}</UserId>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>{Esc(user)}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Enabled>true</Enabled>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>{Esc(exe)}</Command>
    </Exec>
  </Actions>
</Task>
""";
        var tmp = Path.Combine(Path.GetTempPath(), "ComTcpBridge-task.xml");
        File.WriteAllText(tmp, xml, Encoding.Unicode);
        try
        {
            if (Schtasks($"/Create /TN {TaskName} /XML \"{tmp}\" /F") != 0)
                throw new InvalidOperationException("Creating the Task Scheduler task failed");
        }
        finally { try { File.Delete(tmp); } catch { } }
    }
}
