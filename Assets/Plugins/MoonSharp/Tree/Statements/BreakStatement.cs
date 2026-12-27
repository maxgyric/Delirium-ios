using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;


namespace MoonSharp.Interpreter.Tree.Statements
{
	class BreakStatement : Statement
	{
		SourceRef m_Ref;
		bool m_Continue; // Garry's Mod Lua's continue: to the loop's next round

		public BreakStatement(ScriptLoadingContext lcontext, bool isContinue = false)
			: base(lcontext)
		{
			m_Continue = isContinue;
			m_Ref = CheckTokenType(lcontext, isContinue ? TokenType.Continue : TokenType.Break).GetSourceRef();
			lcontext.Source.Refs.Add(m_Ref);
		}



		public override void Compile(ByteCode bc)
		{
			using (bc.EnterSource(m_Ref))
			{
				if (bc.LoopTracker.Loops.Count == 0)
					throw new SyntaxErrorException(this.Script, m_Ref, "<break> at line {0} not inside a loop", m_Ref.FromLine);

				ILoop loop = bc.LoopTracker.Loops.Peek();

				if (loop.IsBoundary())
					throw new SyntaxErrorException(this.Script, m_Ref, "<break> at line {0} not inside a loop", m_Ref.FromLine);

				if (m_Continue) ((Loop)loop).CompileContinue(bc);
				else loop.CompileBreak(bc);
			}
		}
	}
}
