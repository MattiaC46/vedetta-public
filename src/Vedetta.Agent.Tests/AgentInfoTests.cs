using Vedetta.Agent.Core;

namespace Vedetta.Agent.Tests;

public class AgentInfoTests
{
    [Fact]
    public void Version_has_four_numeric_parts()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", AgentInfo.Version);
    }
}
