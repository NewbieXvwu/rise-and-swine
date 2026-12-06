namespace RiseAndSwine.Core
{
	public class DisjointSet
	{
		public DisjointSet(int count)
		{
			parents = new int[count];
			for (int i = 0; i < count; i++)
			{
				parents[i] = i;
			}
		}

		public int FindSet(int x)
		{
			int num = parents[x];
			if (x == num)
			{
				return num;
			}
			return parents[x] = FindSet(num);
		}

		public void Union(int x, int y)
		{
			parents[FindSet(x)] = FindSet(y);
		}

		private int[] parents;
	}
}