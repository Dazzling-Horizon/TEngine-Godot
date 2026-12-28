namespace TEngine.Business.V1;

// Only this pure, deterministic entry point is part of the version 1 contract.
public static class StationRules
{
    public static int Reward(int stationId, int baseReward)
        => stationId == 1001 ? System.Math.Min(99, baseReward + 4) : baseReward;
}
