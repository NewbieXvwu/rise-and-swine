using System;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class ObjectiveSlot : MonoBehaviour
	{
		// The success animation runs this long, and a slot shows at most five
		// snout rewards.
		private const float AnimationDuration = 0.2f;
		private const int MaxSnouts = 5;

		private void Awake()
		{
			m_succeededImage = transform.Find("Succeeded").gameObject;
			m_succeededImage.GetComponent<Renderer>().enabled = false;
			bShrinking = false;
			bGrowing = false;
		}

		public void SetSucceeded()
		{
			bGrowing = true;
			animTimer = AnimationDuration;
		}

		public void SetSucceededImmediate()
		{
			GetComponent<Renderer>().enabled = false;
			m_succeededImage.GetComponent<Renderer>().enabled = true;
		}

		public void SetChallenge(Challenge challenge)
		{
			foreach (Challenge.IconPlacement iconPlacement in challenge.Icons)
			{
				GameObject iconObject = Instantiate<GameObject>(iconPlacement.icon);
				iconObject.transform.parent = transform;
				iconObject.transform.localPosition = iconPlacement.position;
				Material sharedMaterial = iconObject.GetComponent<Renderer>().sharedMaterial;
				iconObject.GetComponent<Renderer>().sharedMaterial = AtlasMaterials.Instance.GetCachedMaterialInstance(sharedMaterial, AtlasMaterials.MaterialType.PartZ);
				iconObject.transform.localScale = new Vector3(iconPlacement.scale, iconPlacement.scale, 1f);
				TimeChallenge timeChallenge = challenge as TimeChallenge;
				if (timeChallenge)
				{
					TimeSpan timeSpan = TimeSpan.FromSeconds((double)timeChallenge.TimeLimit());
					string formattedTime = string.Format("{0:D2}:{1:D2}", timeSpan.Minutes, timeSpan.Seconds);
					TextMeshPro[] timeTexts = GetComponentsInChildren<TextMeshPro>();
					for (int timeTextIndex = 0; timeTextIndex < timeTexts.Length; timeTextIndex++)
					{
						timeTexts[timeTextIndex].text = formattedTime;
					}
				}
			}
		}

		public void SetChallenge(GoalChallenge challenge)
		{
			GameObject iconObject = Instantiate<GameObject>(challenge.Icon.icon);
			iconObject.transform.parent = transform;
			iconObject.transform.localPosition = challenge.Icon.position;
			iconObject.transform.localScale = new Vector3(challenge.Icon.scale, challenge.Icon.scale, 1f);
			Material sharedMaterial = iconObject.GetComponent<Renderer>().sharedMaterial;
			iconObject.GetComponent<Renderer>().sharedMaterial = AtlasMaterials.Instance.GetCachedMaterialInstance(sharedMaterial, AtlasMaterials.MaterialType.PartZ);
		}

		public void ShowSnoutReward(bool show = true, int count = 0, bool parentToParent = true)
		{
			Transform snoutReward = base.transform.Find("SnoutReward");
			if (snoutReward != null)
			{
				snoutReward.gameObject.SetActive(show);
				if (show)
				{
					for (int snoutIndex = 0; snoutIndex < MaxSnouts; snoutIndex++)
					{
						Transform snout = snoutReward.Find(string.Format("SnoutReward{0:00}", snoutIndex + 1));
						// The preview menu's slots have fewer than five snouts.
						if (snout)
						{
							snout.gameObject.SetActive(snoutIndex < count);
						}
					}
				}
			}
			else
			{
				Debug.LogError("ObjectiveSlot: no SnoutReward child", this);
			}
			if (parentToParent)
			{
				snoutReward.parent = snoutReward.parent.parent;
			}
		}

		private void Update()
		{
			if (bGrowing)
			{
				if (animTimer > 0f)
				{
					transform.localScale += Vector3.one * Time.deltaTime;
					animTimer -= Time.deltaTime;
				}
				else
				{
					bGrowing = false;
					bShrinking = true;
					animTimer = AnimationDuration;
					GetComponent<Renderer>().enabled = false;
					m_succeededImage.GetComponent<Renderer>().enabled = true;
				}
			}
			else if (bShrinking)
			{
				if (animTimer > 0f)
				{
					if (transform.localScale.x - Time.deltaTime >= 1f)
					{
						transform.localScale -= Vector3.one * Time.deltaTime;
					}
					animTimer -= Time.deltaTime;
				}
				else
				{
					bShrinking = false;
					animTimer = 0f;
				}
			}
		}

		private GameObject m_succeededImage;

		private bool bShrinking;

		private bool bGrowing;

		private float animTimer;
	}
}
