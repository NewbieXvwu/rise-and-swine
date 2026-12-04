using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

// The cutover tests run in an asmdef that cannot reference the predefined
// Assembly-CSharp, and after the H3 namespace pass its types are no longer in
// the global namespace. Find a game type by its class name, which the pass
// keeps, instead of building "Name, Assembly-CSharp" at run time.
internal static class GameTypeByName
{
	private static readonly Dictionary<string, Type> s_types = new Dictionary<string, Type>(StringComparer.Ordinal);

	public static Type Find(string name)
	{
		if (s_types.TryGetValue(name, out Type type))
		{
			return type;
		}
		Assembly game = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == "Assembly-CSharp");
		if (game == null)
		{
			throw new InvalidOperationException("Assembly-CSharp is not loaded; cannot find " + name);
		}
		Type[] types;
		try
		{
			types = game.GetTypes();
		}
		catch (ReflectionTypeLoadException e)
		{
			types = e.Types.Where(t => t != null).ToArray();
		}
		type = types.SingleOrDefault(t => !t.IsNested && t.Name == name);
		if (type == null)
		{
			throw new InvalidOperationException("Assembly-CSharp has no type named " + name);
		}
		s_types[name] = type;
		return type;
	}
}
