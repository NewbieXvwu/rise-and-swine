using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Replay;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	public partial class Contraption
	{
		// The night vision goggles sit this far up the pig's face.
		private const float NightVisionGogglesOffset = 0.02f;

		public bool HasSuperMagnet
		{
			get
			{
				return m_hasSuperMagnet;
			}
			set
			{
				if (m_hasSuperMagnet != value)
				{
					m_hasSuperMagnet = value;
					if (m_hasSuperMagnet)
					{
						Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.SuperMagnetApplied);
					}
					foreach (BasePart part in m_parts)
					{
						if (part.Id == PartIds.Pig)
						{
							SuperMagnet superMagnet = part.GetComponent<SuperMagnet>();
							if (m_hasSuperMagnet && superMagnet == null)
							{
								part.gameObject.AddComponent<SuperMagnet>();
							}
							else if (!m_hasSuperMagnet && superMagnet != null)
							{
								Destroy(superMagnet);
							}
						}
					}
				}
			}
		}

		public bool HasNightVision
		{
			get
			{
				return m_hasNightVision;
			}
			set
			{
				if (m_hasNightVision != value)
				{
					m_hasNightVision = value;
					if (m_hasNightVision)
					{
						Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.toggleNightVision);
					}
					ApplyNightVisionGoggles();
				}
			}
		}

		public bool HasSuperGlue
		{
			get
			{
				return m_currentGlue != Glue.Type.None;
			}
		}

		public bool HasAlienGlue
		{
			get
			{
				return m_currentGlue == Glue.Type.Alien;
			}
		}

		public bool HasRegularGlue
		{
			get
			{
				return m_currentGlue == Glue.Type.Regular;
			}
		}

		public bool HasTurboCharge
		{
			get
			{
				return m_hasTurboCharge;
			}
			set
			{
				if (m_hasTurboCharge != value)
				{
					m_hasTurboCharge = value;
					if (m_hasTurboCharge)
					{
						ApplyTurboCharge();
					}
					else
					{
						ResetTurboCharge();
					}
				}
			}
		}

		public bool HasGluedParts
		{
			get
			{
				return m_currentGlue != Glue.Type.None && Glue.ContraptionHasGluedParts(this);
			}
		}

		public Glue.Type CurrentGlue
		{
			get
			{
				return m_currentGlue;
			}
		}

		public void ApplySuperGlue(Glue.Type type)
		{
			if (m_currentGlue == Glue.Type.None)
			{
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.SuperGlueApplied);
			}
			m_currentGlue = type;
			Glue.ShowSuperGlue(this, type);
		}

		public void RemoveSuperGlue()
		{
			m_currentGlue = Glue.Type.None;
			Glue.RemoveSuperGlue(this);
		}

		private void AddTurboChargeEffect(GameObject part)
		{
			Transform existingEffect = part.transform.Find(WPFMonoBehaviour.gameData.m_turboChargeEffect.name);
			if (existingEffect == null)
			{
				GameObject effectObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_turboChargeEffect, part.transform.position, Quaternion.identity);
				effectObject.name = WPFMonoBehaviour.gameData.m_turboChargeEffect.name;
				effectObject.transform.parent = part.transform;
			}
		}

		private void ResetTurboCharge()
		{
			m_enginePowerFactor = 1f;
			foreach (BasePart part in m_parts)
			{
				if (part.IsEngine())
				{
					Transform effectTransform = part.transform.Find(WPFMonoBehaviour.gameData.m_turboChargeEffect.name);
					if (effectTransform)
					{
						Destroy(effectTransform.gameObject);
					}
				}
			}
		}

		private void ApplyTurboCharge()
		{
			if (m_enginePowerFactor != WPFMonoBehaviour.gameData.m_turboChargePowerFactor)
			{
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.TurboChargeApplied);
			}
			m_enginePowerFactor = WPFMonoBehaviour.gameData.m_turboChargePowerFactor;
			foreach (BasePart part in m_parts)
			{
				if (part.IsEngine())
				{
					AddTurboChargeEffect(part.gameObject);
				}
			}
		}

		private void ApplyNightVisionGoggles()
		{
			foreach (BasePart part in m_parts)
			{
				if (part.Id == PartIds.Pig)
				{
					if (nightVisionGogglesPrefab == null)
					{
						nightVisionGogglesPrefab = Resources.Load<GameObject>("Prefabs/NightVisionGoggles");
					}
					if (m_hasNightVision && nightVisionGoggles == null)
					{
						nightVisionGoggles = Instantiate<GameObject>(nightVisionGogglesPrefab);
						nightVisionGoggles.transform.parent = part.transform.Find("PigVisualization/Face/MaskHolder");
						nightVisionGoggles.transform.localPosition = Vector3.up * NightVisionGogglesOffset;
						nightVisionGoggles.transform.localScale = Vector3.one;
						PigHat pigHat = part.transform.GetComponentInChildren<PigHat>(true);
						if (pigHat)
						{
							pigHat.Show(false);
						}
					}
					else if (!m_hasNightVision && nightVisionGoggles != null)
					{
						Destroy(nightVisionGoggles);
						PigHat pigHat = part.transform.GetComponentInChildren<PigHat>(true);
						if (pigHat)
						{
							pigHat.Show(true);
						}
					}
				}
			}
		}
	}
}
