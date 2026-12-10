using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class CurrencyParticleBurst : WPFMonoBehaviour
	{
		// Each particle flies out in a random direction at a random speed in this range.
		private const float ParticleMinSpeed = 20f;

		private const float ParticleMaxSpeed = 25f;

		// Default number of particles sent per second.
		private const float DefaultBurstRate = 20f;

		private void Start()
		{
			CurrencyType currencyType = this.currencyType;
			if (currencyType != CurrencyType.SnoutCoin)
			{
				if (currencyType == CurrencyType.Scrap)
				{
					parentButton = ScrapButton.Instance;
				}
			}
			else
			{
				parentButton = SnoutButton.Instance;
			}
			if (burstAmount <= 0 || parentButton == null || parentButton.CurrencyEffect == null)
			{
				CheckDestroy();
				return;
			}
		}

		private void CheckDestroy()
		{
			if (selfDestruct)
			{
				Destroy(gameObject);
			}
		}

		public void Burst()
		{
			if (parentButton == null || parentButton.CurrencyEffect == null)
			{
				return;
			}
			burstRate = Mathf.Clamp(burstRate, 1f, float.PositiveInfinity);
			float delayOffset = 0f;
			for (int i = 0; i < burstAmount; i++)
			{
				parentButton.CurrencyEffect.AddParticle(transform.position, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(ParticleMinSpeed, ParticleMaxSpeed), delayOffset);
				delayOffset += 1f / burstRate;
			}
			CheckDestroy();
		}

		public void SetBurst(int newAmount, float newRate, bool burstNow = true)
		{
			burstAmount = newAmount;
			burstRate = newRate;
			if (burstNow)
			{
				Burst();
			}
		}

		[SerializeField]
		private CurrencyType currencyType = CurrencyType.SnoutCoin;

		[SerializeField]
		private int burstAmount = 1;

		[SerializeField]
		private float burstRate = DefaultBurstRate;

		[SerializeField]
		private bool selfDestruct = true;

		private SoftCurrencyButton parentButton;
	}
}
