The GMod part of the game (Assets/Scripts/Gmod, the Lua library, MoonSharp, the native reader) run on Linux without Unity:
`unity.cs` stands in for the engine, `game.cs` for the rest of the game, `raster.cs` draws the command buffers in software.

    cargo rustc -p delirium-bsp --release --lib --crate-type cdylib     (in native/; link the .so beside t.dll)
    ./build.sh && dotnet t.dll <weapon class or all> [pics] [capsule]   (addons' .gma in /tmp/gmdata/mods; pictures in /tmp/gmout)

Paths are at the top of build.sh, prof.py and in unity.cs. PROF=1 times each hook. No addon's files are kept here.
