using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Traincrew_MultiATS_Server.Data;
using Traincrew_MultiATS_Server.IT.TestUtilities;

namespace Traincrew_MultiATS_Server.IT.Service;

[Collection("WebApplication")]
public class DbCommandCounterTest
{
    [Fact]
    public void DisposeReleasesEveryListenerAndDoesNotSubscribeAgain()
    {
        using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().Options);
        using var first = new DiagnosticListener("Microsoft.EntityFrameworkCore");
        using var second = new DiagnosticListener("Microsoft.EntityFrameworkCore");
        var eventName = RelationalEventId.CommandExecuted.Name;
        Assert.NotNull(eventName);
        var counter = new DbCommandCounter(context);
        try
        {
            Assert.True(first.IsEnabled(eventName));
            Assert.True(second.IsEnabled(eventName));
        }
        finally
        {
            counter.Dispose();
        }

        Assert.False(first.IsEnabled(eventName));
        Assert.False(second.IsEnabled(eventName));
        counter.OnNext(first);
        Assert.False(first.IsEnabled(eventName));
    }
}
