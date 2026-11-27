using Vedetta.Server.Agents;
using Vedetta.Server.Data;

namespace Vedetta.Server.Tests;

public class EnrollmentPolicyTests
{
    [Theory]
    [InlineData(true, AgentStatus.Pending)]
    [InlineData(false, AgentStatus.Active)]
    public void New_agent_follows_the_approval_setting(bool manualApproval, string expected) =>
        Assert.Equal(expected, EnrollmentPolicy.StatusAfterEnroll(null, manualApproval));

    [Fact]
    public void Active_agent_enrolling_again_without_reset_goes_back_to_pending()
    {
        var existing = new Agent { Status = AgentStatus.Active };

        Assert.Equal(AgentStatus.Pending, EnrollmentPolicy.StatusAfterEnroll(existing, manualApproval: true));
        Assert.Equal(AgentStatus.Active, EnrollmentPolicy.StatusAfterEnroll(existing, manualApproval: false));
    }

    [Fact]
    public void Active_agent_reset_by_the_administrator_stays_active()
    {
        var existing = new Agent { Status = AgentStatus.Active, ReenrollRequested = true };

        Assert.Equal(AgentStatus.Active, EnrollmentPolicy.StatusAfterEnroll(existing, manualApproval: true));
    }

    [Theory]
    [InlineData(AgentStatus.Pending)]
    [InlineData(AgentStatus.Disabled)]
    public void Pending_or_disabled_agent_keeps_its_status(string status)
    {
        var existing = new Agent { Status = status };

        Assert.Equal(status, EnrollmentPolicy.StatusAfterEnroll(existing, manualApproval: true));
        Assert.Equal(status, EnrollmentPolicy.StatusAfterEnroll(existing, manualApproval: false));
    }

    [Fact]
    public void Groups_are_created_by_agents_only_without_manual_approval()
    {
        Assert.False(EnrollmentPolicy.MayCreateGroup(manualApproval: true));
        Assert.True(EnrollmentPolicy.MayCreateGroup(manualApproval: false));
    }
}
