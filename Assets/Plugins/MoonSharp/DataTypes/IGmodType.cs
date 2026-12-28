namespace MoonSharp.Interpreter
{
	/// <summary>A type of Garry's Mod's own (Vector, Angle, VMatrix): type() says its name, getmetatable() its metatable.</summary>
	public interface IGmodType { Table Meta { get; } }
}
