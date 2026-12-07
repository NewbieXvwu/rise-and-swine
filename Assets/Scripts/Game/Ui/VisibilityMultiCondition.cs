using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class VisibilityMultiCondition : MonoBehaviour
	{
		private void Awake()
		{
			if (!Singleton<VisibilityConditionManager>.IsInstantiated())
			{
				return;
			}
			lastStates = new bool[conditions.Length];
			m_renderer = gameObject.GetComponent<Renderer>();
			m_collider = gameObject.GetComponent<Collider>();
			m_transform = gameObject.transform;
			for (int conditionIndex = 0; conditionIndex < conditions.Length; conditionIndex++)
			{
				Singleton<VisibilityConditionManager>.Instance.SubscribeToConditionChange(new VisibilityConditionManager.ConditionChange(OnConditionChange), conditions[conditionIndex].condition);
			}
			UpdateState(true);
		}

		private void OnDestroy()
		{
			if (!Singleton<VisibilityConditionManager>.IsInstantiated())
			{
				return;
			}
			for (int conditionIndex = 0; conditionIndex < conditions.Length; conditionIndex++)
			{
				Singleton<VisibilityConditionManager>.Instance.UnsubscribeToConditionChange(new VisibilityConditionManager.ConditionChange(OnConditionChange), conditions[conditionIndex].condition);
			}
		}

		private void UpdateState(bool force = false)
		{
			bool allVisible = true;
			for (int stateIndex = 0; stateIndex < lastStates.Length; stateIndex++)
			{
				if (!lastStates[stateIndex])
				{
					allVisible = false;
					break;
				}
			}
			if (allVisible != lastState || force)
			{
				lastState = allVisible;
				SetEnabled(allVisible);
			}
		}

		private void OnConditionChange(VisibilityCondition.Condition condition, bool state)
		{
			int index;
			if (GetConditionIndex(condition, out index))
			{
				lastStates[index] = ((!conditions[index].not) ? state : (!state));
				UpdateState(false);
			}
		}

		private bool GetConditionIndex(VisibilityCondition.Condition condition, out int index)
		{
			index = 0;
			for (int conditionIndex = 0; conditionIndex < conditions.Length; conditionIndex++)
			{
				if (conditions[conditionIndex].condition == condition)
				{
					index = conditionIndex;
					return true;
				}
			}
			return false;
		}

		private void SetEnabled(bool enabled)
		{
			bool changed = false;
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

		[SerializeField]
		private VisibilityCondition.ConditionStruct[] conditions;

		[SerializeField]
		private bool disableGameObject;

		private bool[] lastStates;

		private bool lastState;

		private Renderer m_renderer;

		private Collider m_collider;

		private Transform m_transform;
	}
}
