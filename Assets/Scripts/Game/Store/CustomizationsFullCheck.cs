using System.Collections;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.SpineBake;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Store
{
	public class CustomizationsFullCheck : WPFMonoBehaviour
	{
		// The override driver is parked far off screen.
		private const float OffscreenX = 10000f;

		public bool AllCommon
		{
			get
			{
				return CustomizationManager.CustomizationCount(BasePart.PartTier.Common, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
			}
		}

		public bool AllRare
		{
			get
			{
				return CustomizationManager.CustomizationCount(BasePart.PartTier.Rare, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
			}
		}

		public bool AllEpic
		{
			get
			{
				return CustomizationManager.CustomizationCount(BasePart.PartTier.Epic, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
			}
		}

		private void Awake()
		{
			Check();
		}

		public void Check()
		{
			bool allCommon = AllCommon;
			bool allRare = AllRare;
			bool allEpic = AllEpic;
			m_commonTierIndicator.SetActive(allCommon);
			m_rareTierIndicator.SetActive(allRare);
			m_epicTierIndicator.SetActive(allEpic);
			HideCompletedLamp(allCommon, m_lamp1, ref m_lamp1Hidden);
			HideCompletedLamp(allRare, m_lamp2, ref m_lamp2Hidden);
			HideCompletedLamp(allEpic, m_lamp3, ref m_lamp3Hidden);
		}

		private void HideCompletedLamp(bool complete, SpineCompactBoneOverride lamp, ref bool hidden)
		{
			if (!complete || hidden) return;
			hidden = true;
			StartCoroutine(HideLamp(lamp));
		}

		private static IEnumerator HideLamp(SpineCompactBoneOverride lamp)
		{
			yield return null;
			Transform bone = lamp.transform;
			Transform driver = new GameObject(bone.name + " [Override]").transform;
			driver.SetParent(bone.parent, false);
			driver.localRotation = bone.localRotation;
			driver.localScale = bone.localScale;
			driver.position = new Vector3(OffscreenX, 0f, 0f);
			lamp.Source = driver;
			lamp.Position = lamp.Rotation = lamp.Scale = true;
		}

		[FormerlySerializedAs("commonTierIndicator")]
		[SerializeField]
		private GameObject m_commonTierIndicator;

		[FormerlySerializedAs("rareTierIndicator")]
		[SerializeField]
		private GameObject m_rareTierIndicator;

		[FormerlySerializedAs("epicTierIndicator")]
		[SerializeField]
		private GameObject m_epicTierIndicator;

		[SerializeField]
		private SpineCompactBoneOverride m_lamp1;

		[SerializeField]
		private SpineCompactBoneOverride m_lamp2;

		[SerializeField]
		private SpineCompactBoneOverride m_lamp3;

		private bool m_lamp1Hidden;
		private bool m_lamp2Hidden;
		private bool m_lamp3Hidden;
	}
}
