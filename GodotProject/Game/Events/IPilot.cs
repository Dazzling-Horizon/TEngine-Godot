using TEngine;

namespace GameLogic;

[EventInterface("Pilot")]
internal interface IPilot
{
    void EnergyChanged(int energy);
    void Arrived(int stationId, string name, int energy);
}
