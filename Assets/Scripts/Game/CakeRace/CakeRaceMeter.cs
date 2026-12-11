using System.Collections;
using RiseAndSwine.Localization;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	public class CakeRaceMeter : MonoBehaviour
	{
		// The meter shows five cakes, starting each one this far after the
		// previous, and clamps an opponent's level for display.
		private const int CakeCount = 5;
		private const float AnimationStep = 0.2f;
		private const int MaxDisplayLevel = 999;

		private void Awake()
		{
			WorldText.DisableRichText(nameLabel);
		}

		public void EatCake()
		{
			if (currentCake >= 0 && currentCake < cakes.Length)
			{
				cakes[currentCake].State.SetAnimation(0, eatAnimationName, false);
				currentCake++;
			}
		}

		public void ResetCakes()
		{
			currentCake = 0;
			if (cakes == null)
			{
				StartCoroutine(Init());
			}
			else
			{
				for (int i = CakeCount - 1; i >= 0; i--)
				{
					if (cakes[i] != null)
					{
						StartCoroutine(DelayAnimation(cakes[i], 1f + AnimationStep * (float)i));
					}
				}
			}
		}

		private IEnumerator DelayAnimation(SpineCompactPlayback anim, float seconds)
		{
			Renderer rend = anim.GetComponent<Renderer>();
			rend.enabled = false;
			yield return new WaitForSeconds(seconds);
			anim.State.SetAnimation(0, introAnimationName, false);
			anim.State.AddAnimation(0, idleAnimationName, true, 0f);
			yield return null;
			rend.enabled = true;
			yield break;
		}

		private IEnumerator Init()
		{
			yield return null;
			cakes = new SpineCompactPlayback[CakeCount];
			for (int i = 0; i < CakeCount; i++)
			{
				Transform transform = base.transform.Find(string.Format("Cakes/Cake{0}", i));
				if (transform != null)
				{
					cakes[i] = transform.GetComponent<SpineCompactPlayback>();
				}
				else
				{
					Debug.LogError("CakeRaceMeter: no Cakes/Cake" + i + " child", this);
				}
			}
			ResetCakes();
			yield break;
		}

		public void SetScoreLabel(string text)
		{
			TextMeshHelper.UpdateTextMeshes(scoreLabel, text, false);
		}

		public void SetPlayerInfo(string name, int level, bool refreshTranslation = false)
		{
			if (string.IsNullOrEmpty(name))
			{
				name = "anonpig";
			}
			if (refreshTranslation)
			{
				// The local player's labels have TextMeshLocale in the prefab, the
				// opponent's do not. Add it so the key resolves and the locale font
				// is used for CJK names.
				TextMeshHelper.EnsureTextMeshLocale(nameLabel);
			}
			TextMeshHelper.UpdateTextMeshes(nameLabel, name, refreshTranslation);
			TextMeshHelper.UpdateTextMeshes(levelLabel, Mathf.Clamp(level, 0, MaxDisplayLevel).ToString(), refreshTranslation);
		}

		[SerializeField]
		private string introAnimationName;

		[SerializeField]
		private string idleAnimationName;

		[SerializeField]
		private string eatAnimationName;

		[SerializeField]
		private TextMeshPro[] scoreLabel;

		[SerializeField]
		private TextMeshPro[] nameLabel;

		[SerializeField]
		private TextMeshPro[] levelLabel;

		private SpineCompactPlayback[] cakes;

		private int currentCake;
	}
}
