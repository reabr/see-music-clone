using SeeMusicClone.Core.Practice;

namespace SeeMusicClone.Core.Tests.Practice;

public class PracticeLoopTests
{
    [Fact]
    public void NewLoop_IsNotActive()
    {
        var loop = new PracticeLoop();

        Assert.False(loop.IsRangeSet);
        Assert.False(loop.IsActive);
        Assert.False(loop.ReachedEnd(10));
    }

    [Fact]
    public void SettingStartThenEnd_MakesAnActiveRangeWhenEnabled()
    {
        var loop = new PracticeLoop { IsEnabled = true };

        loop.SetStart(12.5);
        Assert.False(loop.IsRangeSet);
        Assert.True(loop.SetEnd(30.0));

        Assert.True(loop.IsRangeSet);
        Assert.True(loop.IsActive);
        Assert.Equal(12.5, loop.StartSeconds);
        Assert.Equal(30.0, loop.EndSeconds);
    }

    [Fact]
    public void SettingEnd_WithoutStart_LoopsFromTheBeginning()
    {
        var loop = new PracticeLoop { IsEnabled = true };

        Assert.True(loop.SetEnd(20.0));

        Assert.Equal(0.0, loop.StartSeconds);
        Assert.Equal(20.0, loop.EndSeconds);
    }

    [Fact]
    public void SettingEnd_BeforeStart_IsRejected()
    {
        var loop = new PracticeLoop();
        loop.SetStart(30.0);

        Assert.False(loop.SetEnd(10.0));
        Assert.False(loop.SetEnd(30.0));
        Assert.Null(loop.EndSeconds);
        Assert.Equal(30.0, loop.StartSeconds);
    }

    [Fact]
    public void MovingStartPastEnd_DropsTheEnd()
    {
        var loop = new PracticeLoop { IsEnabled = true };
        loop.SetStart(10.0);
        loop.SetEnd(20.0);

        loop.SetStart(25.0);

        Assert.Equal(25.0, loop.StartSeconds);
        Assert.Null(loop.EndSeconds);
        Assert.False(loop.IsActive);
    }

    [Fact]
    public void MovingStartBeforeEnd_KeepsTheEnd()
    {
        var loop = new PracticeLoop { IsEnabled = true };
        loop.SetStart(10.0);
        loop.SetEnd(20.0);

        loop.SetStart(5.0);

        Assert.Equal(5.0, loop.StartSeconds);
        Assert.Equal(20.0, loop.EndSeconds);
        Assert.True(loop.IsActive);
    }

    [Fact]
    public void ReachedEnd_OnlyWhenEnabledAndAtOrPastTheEnd()
    {
        var loop = new PracticeLoop();
        loop.SetStart(10.0);
        loop.SetEnd(20.0);

        Assert.False(loop.ReachedEnd(25.0)); // range set but looping switched off

        loop.IsEnabled = true;
        Assert.False(loop.ReachedEnd(19.99));
        Assert.True(loop.ReachedEnd(20.0));
        Assert.True(loop.ReachedEnd(25.0));
    }

    [Fact]
    public void Contains_IsHalfOpen()
    {
        var loop = new PracticeLoop();
        loop.SetStart(10.0);
        loop.SetEnd(20.0);

        Assert.False(loop.Contains(9.99));
        Assert.True(loop.Contains(10.0));
        Assert.True(loop.Contains(19.99));
        Assert.False(loop.Contains(20.0));
    }

    [Fact]
    public void Clear_RemovesTheRange()
    {
        var loop = new PracticeLoop { IsEnabled = true };
        loop.SetStart(10.0);
        loop.SetEnd(20.0);

        loop.Clear();

        Assert.False(loop.IsRangeSet);
        Assert.False(loop.IsActive);
    }
}
