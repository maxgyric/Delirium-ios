using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree
{
	internal class Loop : ILoop
	{
		public RuntimeScopeBlock Scope;
		public List<Instruction> BreakJumps = new List<Instruction>();
		public List<Instruction> ContinueJumps = new List<Instruction>(); // Garry's Mod Lua's continue

		public void CompileContinue(ByteCode bc)
		{
			bc.Emit_Exit(Scope);
			ContinueJumps.Add(bc.Emit_Jump(OpCode.Jump, -1));
		}

		public void SetContinue(int at)
		{
			foreach (Instruction i in ContinueJumps)
				i.NumVal = at;
		}

		public void CompileBreak(ByteCode bc)
		{
			bc.Emit_Exit(Scope);
			BreakJumps.Add(bc.Emit_Jump(OpCode.Jump, -1));
		}

		public bool IsBoundary()
		{
			return false;
		}
	}

	internal class LoopBoundary : ILoop
	{
		public void CompileBreak(ByteCode bc)
		{
			throw new InternalErrorException("CompileBreak called on LoopBoundary");
		}

		public bool IsBoundary()
		{
			return true;
		}
	}

}
