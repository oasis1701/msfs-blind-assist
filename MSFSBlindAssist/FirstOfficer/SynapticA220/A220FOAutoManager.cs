namespace MSFSBlindAssist.FirstOfficer.SynapticA220;

/// <summary>
/// Synaptic A220 flap-management placeholder (the Fenix's shape). Gear and autopilot engagement
/// are the app-wide UniversalAutomationService's. There is no auto-flap schedule: the A220
/// publishes no flap-retraction/extension speed (F, S, green dot, VFE-next) as a variable — its
/// speed tape is drawn inside the Pro Line Fusion displays — so <see cref="AutoFlapsEnabled"/> is
/// stored from settings and never acted on, and flaps in flight stay the Captain's.
/// </summary>
public sealed class A220FOAutoManager : IFoAutoManager
{
    public bool AutoFlapsEnabled { get; set; }
    public void Reset() { }
    public void Update(double altitudeMsl, double verticalSpeedFpm, double altitudeAgl, double airspeedKts, bool onGround) { }
}
