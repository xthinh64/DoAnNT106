using OnlineChessGame.Server;
using Xunit;

public class EloPolicyTests
{
    [Theory]
    [InlineData(600,600,1,16)]
    [InlineData(600,600,0.5,0)]
    [InlineData(600,600,0,-16)]
    [InlineData(1200,1200,1,16)]
    [InlineData(1200,1200,0.5,0)]
    [InlineData(1200,1200,0,-16)]
    [InlineData(1400,1200,1,8)]
    [InlineData(1400,1200,0.5,-8)]
    [InlineData(1400,1200,0,-24)]
    public void InternalPolicyComputesSingleZeroSumDelta(int own,int opponent,double score,int expected)
        => Assert.Equal(expected, EloPolicy.Delta(own,opponent,score));

    [Fact]
    public void DefaultRatingMatchesNetworkContract()
    {
        Assert.Equal(600, EloPolicy.DefaultRating);
        Assert.Equal(OnlineChessGame.Network.PlayerProfile.DefaultElo, EloPolicy.DefaultRating);
    }
}
