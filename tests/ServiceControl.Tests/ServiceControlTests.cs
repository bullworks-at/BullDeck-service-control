using ServiceControl;
using Xunit;

public class ViewTests
{
    [Fact] public void Laeuft_ist_gruen() => Assert.Equal(View.Green, View.For("service", "Spooler", "", RunState.Running, null).Bg);
    [Fact] public void Gestoppt_ist_rot() => Assert.Equal(View.Red, View.For("service", "Spooler", "", RunState.Stopped, null).Bg);
    [Fact] public void Ohne_Auswahl_einrichten() => Assert.Equal("einrichten", View.For("process", "", "", RunState.Unknown, null).Value);
    [Fact] public void Nach_Druecken_startet() => Assert.Equal(View.Busy, View.For("service", "x", "", RunState.Stopped, true).Bg);
    [Fact] public void Mit_Anzeigetext_kein_eigener_Name() => Assert.Equal("", View.For("service", "Spooler", "Drucker", RunState.Running, null).Caption);
    [Fact] public void Prozessname_ohne_exe() => Assert.Equal("notepad", View.For("process", "Notepad.exe", "", RunState.Running, null).Caption.ToLowerInvariant());

    [Theory]
    [InlineData(RunState.Running, false)]
    [InlineData(RunState.Stopped, true)]
    [InlineData(RunState.Starting, null)]
    [InlineData(RunState.NotFound, null)]
    public void Aktion_je_Zustand(RunState s, bool? start) => Assert.Equal(start, View.ActionFor(s));

    [Theory]
    [InlineData("10300", 10300)]
    [InlineData(":8123", 8123)]
    [InlineData("10300 – python.exe", 10300)]
    [InlineData("abc", null)]
    [InlineData("70000", null)]
    public void Port_lesen(string s, int? p) => Assert.Equal(p, Watch.ParsePort(s));

    [Fact] public void Port_Titel() => Assert.Equal("Port 10300", View.For("port", "10300", "", RunState.Running, null).Caption);

    [Fact] public void Dienststatus() { Assert.Equal(RunState.Running, Watch.FromServiceState(4)); Assert.Equal(RunState.Stopped, Watch.FromServiceState(1)); }
}

public class RunnerTests
{
    [Fact]
    public void Bat_Pfad_wird_mit_call_aufgerufen()
    {
        var b = Runner.BuildBatch("E:\\a b\\start.bat\r\nnet start \"x\"\n\"C:\\x.cmd\"\ncall y.bat\n\n");
        Assert.Contains("call \"E:\\a b\\start.bat\"", b);
        Assert.Contains("net start \"x\"", b);
        Assert.Contains("call \"C:\\x.cmd\"", b);
        Assert.Contains("\r\ncall y.bat\r\n", b);
        Assert.StartsWith("@echo off", b);
    }

    [Fact] public void Dienst_Standardbefehle() { Assert.Equal("net start \"Spooler\"", Runner.DefaultScript("service", "Spooler", true)); Assert.Null(Runner.DefaultScript("process", "a", true)); }
}
