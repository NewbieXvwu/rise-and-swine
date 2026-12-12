using System;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class VisibilityCondition : WPFMonoBehaviour
	{
		private void Awake()
		{
			m_renderer = gameObject.GetComponent<Renderer>();
			m_collider = gameObject.GetComponent<Collider>();
			m_transform = gameObject.transform;
			if (Singleton<VisibilityConditionManager>.IsInstantiated())
			{
				Singleton<VisibilityConditionManager>.Instance.SubscribeToConditionChange(new VisibilityConditionManager.ConditionChange(SetEnabled), m_condition);
			}
		}

		private void OnDestroy()
		{
			if (Singleton<VisibilityConditionManager>.IsInstantiated())
			{
				Singleton<VisibilityConditionManager>.Instance.UnsubscribeToConditionChange(new VisibilityConditionManager.ConditionChange(SetEnabled), m_condition);
			}
		}

		public void UpdateState()
		{
			if (Singleton<VisibilityConditionManager>.IsInstantiated())
			{
				SetEnabled(m_condition, Singleton<VisibilityConditionManager>.Instance.GetState(m_condition));
			}
		}

		private void SetEnabled(Condition condition, bool enabled)
		{
			if (condition != this.m_condition)
			{
				return;
			}
			bool changed = false;
			if (m_not)
			{
				enabled = !enabled;
			}
			if (m_renderer && m_renderer.enabled != enabled)
			{
				changed = true;
				m_renderer.enabled = enabled;
			}
			if (m_collider && m_collider.enabled != enabled)
			{
				changed = true;
				m_collider.enabled = enabled;
			}
			if (changed || !m_renderer)
			{
				int childCount = m_transform.childCount;
				for (int childIndex = 0; childIndex < childCount; childIndex++)
				{
					Transform child = m_transform.GetChild(childIndex);
					Renderer childRenderer = child.GetComponent<Renderer>();
					if (childRenderer && childRenderer.enabled != enabled)
					{
						childRenderer.enabled = enabled;
					}
				}
			}
			if (disableGameObject)
			{
				gameObject.SetActive(enabled);
			}
		}

		[FormerlySerializedAs("condition")]
		[SerializeField]
		private Condition m_condition;

		[FormerlySerializedAs("not")]
		[SerializeField]
		private bool m_not;

		[SerializeField]
		private bool disableGameObject;

		private Renderer m_renderer;

		private Collider m_collider;

		private Transform m_transform;

		[Serializable]
		public struct ConditionStruct
		{
			public Condition condition;

			public bool not;
		}

		public enum Condition
		{
			None,
			HasValidContraption,
			ShowEngineButton,
			HasRockets,
			IsPausedWhileRunning,
			HasContraption,
			QuestModeCanBuild,
			IsPuzzleMode,
			ShowPauseMenuReplayButton,
			HasMotorWheels,
			HasFans,
			HasPropellers,
			HasRotors,
			ShowBuyBluePrintButton,
			ShowAutoBuildButton,
			ShowTutorialButton,
			IsAutoBuilding,
			CanClearContraption,
			IsNotAutoBuilding,
			ShowBuildModeButtons,
			ShopAvailable,
			ChiefPigExploded,
			ShowSuperMechanicSwitch,
			IsSandbox,
			ShowSchematicsButton,
			EveryPlayAvailable,
			EveryPlayAvailableAndRecorded,
			EveryPlayRecording,
			GameCenterAvailable,
			IsFreeVersion,
			IsHDVersion,
			IsOdyssey,
			IsIOS,
			CheatsEnabled,
			IsDebugBuild,
			CollectedFreeShopLootcrate,
			HasNewParts,
			LessCheats,
			HasNetwork,
			BoughtFieldOfDreams,
			DailyChallengeComplete,
			IsCakeRaceMode,
			IsDecember
		}
	}
}
