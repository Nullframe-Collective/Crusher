using Il2Cpp;

namespace Crusher;

internal readonly record struct CrSkill(string Name, string Key, float Left, bool Active);

internal abstract class CrAbilities
{
    protected CrAbilities(CrView view)
    {
        View = view;
    }

    protected CrView View { get; }

    internal virtual bool Busy => false;

    internal virtual float SpeedFactor => 1f;

    internal virtual void Update(PlayerNetworkController avatar, FPScontroller controller)
    {
    }

    internal virtual void LateUpdate(PlayerNetworkController avatar, FPScontroller controller)
    {
    }

    internal virtual void Land(float fallSpeed, bool slammed)
    {
    }

    internal virtual void Stop()
    {
    }

    internal abstract IEnumerable<CrSkill> Skills();
}

internal abstract class CrLook
{
    internal abstract void Attach(PlayerNetworkController avatar, bool local);

    internal abstract void Update(CrView view, PlayerNetworkController avatar);

    internal virtual void LateUpdate(CrView view)
    {
    }

    internal abstract void OnEvent(CrView view, CrMessage message);

    internal abstract void Detach();
}
