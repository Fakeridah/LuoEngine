# Layer mask contract

From the engine root, run

    dotnet run --project Tests/LayerMaskContract/Luo.LayerMaskContract.Tests.csproj -c Release -- Games/LUO/LUO.luoproject

The probe checks known and unknown names, duplicates, bit 31, null inputs and the LUO project layer and tag values. It opens project metadata without starting a game session.

Unity reference behavior is documented in the [Unity C# reference](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Runtime/Export/Scripting/LayerMask.bindings.cs).

For native query checks, set LUO_NATIVE_DIR to the directory containing the matching LuoNative.dll and append --native after the project path. The test uses the project's named layers to filter actual physics rays.

    dotnet run --project Tests/LayerMaskContract/Luo.LayerMaskContract.Tests.csproj -c Release -- Games/LUO/LUO.luoproject --native
