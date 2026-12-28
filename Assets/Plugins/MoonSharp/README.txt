MoonSharp 2.0 (BSD 3-clause, LICENSE.txt): https://github.com/moonsharp-devs/moonsharp, src/MoonSharp.Interpreter.
The Lua that Garry's Mod addons' weapons are written in (GmodLua.cs). Changed here for Garry's Mod's Lua:
  Tree/Lexer/Lexer.cs   !  &&  ||  //comment  /* comment */
  Tree/Lexer/Token*.cs, Tree/Statement.cs, Tree/Statements/BreakStatement.cs, Tree/Loop.cs and the four loops:
                        continue
  DataTypes/Closure.cs, Script.cs   Closure.DefinedAt (where a function is written)
  DataStructs/FastStack.cs, Execution/VM/Processor/Processor.cs   a stack overflow is a Lua error; an error leaves the stacks clean
  Tree/Statements/LabelStatement.cs, Execution/Scopes/BuildTimeScopeBlock.cs   goto to a label at its block's end over locals (Lua 5.2's rule)
  Platforms/PlatformAutoDetector.cs   Unity seen by a quick type lookup (no scan of every type), the default script loader the file system's (no Resources call from a thread)

  DataTypes/Table.cs    its pairs in an array and one hash (a linked list with three dictionaries before): several times faster, far less garbage
  CoreLib/BasicModule.cs, CoreLib/MetaTableModule.cs   type() and getmetatable() of Garry's Mod's own types (Vector, Angle, VMatrix: GmodMath.cs)
