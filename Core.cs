using MelonLoader;

[assembly: MelonInfo(typeof(Crusher.Core), "Crusher", "0.1.0", "Nullframe Collective")]
[assembly: MelonGame("ZeoWorks", "Slendytubbies 3")]
[assembly: MelonAdditionalDependencies("CustomGameModesFramework")]
[assembly: MelonColor(255, 120, 200, 255)]

namespace Crusher;

public sealed class Core : MelonMod
{
    public override void OnInitializeMelon()
    {
        LoggerInstance.Msg("Initialized. VS Crusher is ready.");
    }

    public override void OnUpdate()
    {
        try
        {
            CrusherMode.Current?.Update();
        }
        catch (Exception exception)
        {
            LoggerInstance.Error("Update: " + exception);
        }
    }

    public override void OnLateUpdate()
    {
        try
        {
            CrusherMode.Current?.LateUpdate();
        }
        catch (Exception exception)
        {
            LoggerInstance.Error("LateUpdate: " + exception);
        }
    }
}
