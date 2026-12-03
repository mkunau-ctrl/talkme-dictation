using TalkMe.Core;

namespace TalkMe.Tests;

public class TextTargetTests
{
    [Theory]
    [InlineData("Progman", "SysListView32")]
    [InlineData("WorkerW", null)]
    [InlineData("Shell_TrayWnd", "ToolbarWindow32")]
    [InlineData("Notepad", null)]
    [InlineData("CabinetWClass", "DirectUIHWND")]
    [InlineData("SomeApp", "Button")]
    public void Detects_no_text_field(string fg, string? focus) => Assert.True(TextTarget.NoTextField(fg, focus));

    [Theory]
    [InlineData("Notepad", "Edit")]
    [InlineData("Chrome_WidgetWin_1", "Chrome_RenderWidgetHostHWND")]
    [InlineData("OpusApp", "_WwG")]
    [InlineData("UnknownApp", "UnknownChild")]
    public void Assumes_text_field_when_unsure(string fg, string focus) => Assert.False(TextTarget.NoTextField(fg, focus));
}
