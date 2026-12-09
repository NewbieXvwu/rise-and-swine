using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class CurrencyParticleBurst : WPFMonoBehaviour
	{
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
				parentButton.CurrencyEffect.AddParticle(transform.position, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(20f, 25f), delayOffset);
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
		private float burstRate = 20f;

		[SerializeField]
		private bool selfDestruct = true;

		private SoftCurrencyButton parentButton;
	}
}
