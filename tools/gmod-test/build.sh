#!/bin/bash
# csc over the real files + stubs
S=$(ls -d /usr/lib/dotnet/sdk/8* 2>/dev/null | tail -1); [ -z "$S" ] && S=$(ls -d /usr/share/dotnet/sdk/8* | tail -1)
R=$(ls -d $(dirname $(dirname $S))/packs/Microsoft.NETCore.App.Ref/8*/ref/net8.0 | tail -1)
A=/home/claude/delirium-ios/Assets
rm -f refs.rsp; for d in $R/*.dll; do echo "-r:$d" >> refs.rsp; done
rm -f std.rsp; for d in /usr/lib/dotnet/packs/NETStandard.Library.Ref/*/ref/netstandard2.1/*.dll; do echo "-r:$d" >> std.rsp; done
if [ ! -f ms.dll ] || [ -n "$(find $A/Plugins/MoonSharp -name '*.cs' -newer ms.dll | head -1)" ]; then
 find $A/Plugins/MoonSharp -name '*.cs' > ms.lst; dotnet $S/Roslyn/bincore/csc.dll -nologo -noconfig -nostdlib -optimize+ -langversion:9 -nowarn:CS0649,CS0169,CS1591,CS0618,CS8632 -target:library -out:ms.dll @std.rsp $(grep -o 'define:[A-Z_;]*' $A/Plugins/MoonSharp/*.rsp 2>/dev/null | sed 's/^/-/') @ms.lst || exit 1; fi
python3 prof.py; dotnet $S/Roslyn/bincore/csc.dll -nologo -noconfig -nostdlib -optimize+ -unsafe -langversion:9 -nowarn:CS0649,CS0169,CS0414,CS0162,CS0436,CS0626,CS0219 -target:exe -out:t.dll @refs.rsp -r:ms.dll unity.cs game.cs raster.cs run.cs $(ls $A/Scripts/Gmod/*.cs | grep -v GmodLua.cs) GmodLuaP.cs $A/Scripts/FxKillCam.cs
