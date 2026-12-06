using System;
using Random = UnityEngine.Random;

namespace RiseAndSwine.Core
{
	// An independent stream using Unity's native distribution, including float
	// endpoints and the integer overload's exclusive upper bound.
	internal sealed class GameplayRandom
	{
		private Random.State state;

		public GameplayRandom(int seed)
		{
			var global = Random.state;
			try
			{
				Random.InitState(seed);
				state = Random.state;
			}
			finally
			{
				Random.state = global;
			}
		}

		public float Range(float minimum, float maximum)
		{
			using var draw = new Draw(this);
			return Random.Range(minimum, maximum);
		}

		public int Range(int minimum, int maximum)
		{
			using var draw = new Draw(this);
			return Random.Range(minimum, maximum);
		}

		public float Value()
		{
			using var draw = new Draw(this);
			return Random.value;
		}

		// All draws are synchronous on Unity's main thread.
		private readonly struct Draw : IDisposable
		{
			private readonly GameplayRandom owner;
			private readonly Random.State global;

			public Draw(GameplayRandom owner)
			{
				this.owner = owner;
				global = Random.state;
				Random.state = owner.state;
			}

			public void Dispose()
			{
				owner.state = Random.state;
				Random.state = global;
			}
		}
	}
}
