using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>A soda bottle's cork after it pops: it flies and spins for its lifetime, then disappears.</summary>
	public class Cork : WPFMonoBehaviour
	{
		public void Fly(Vector3 velocity, float rotation, float lifetime)
		{
			this.velocity = velocity;
			this.rotation = rotation;
			this.lifetime = lifetime;
			flying = true;
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bottleCork, transform.position);
		}

		private void Update()
		{
			if (flying)
			{
				transform.position += Time.deltaTime * (velocity + Time.deltaTime * 9.81f * Vector3.down);
				transform.rotation *= Quaternion.AngleAxis(Time.deltaTime * rotation, Vector3.forward);
				lifetime -= Time.deltaTime;
				if (lifetime <= 0f)
				{
					Destroy(gameObject);
				}
			}
		}

		private bool flying;

		private Vector3 velocity;

		private float lifetime;

		private float rotation;
	}
}
