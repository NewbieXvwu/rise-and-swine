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
			for (int i = 0; i < conditions.Length; i++)
			{
				Singleton<VisibilityConditionManager>.Instance.SubscribeToConditionChange(new VisibilityConditionManager.ConditionChange(OnConditionChange), conditions[i].condition);
			}
			UpdateState(true);
		}

		private void OnDestroy()
		{
			if (!Singleton<VisibilityConditionManager>.IsInstantiated())
			{
				return;
			}
			for (int i = 0; i < conditions.Length; i++)
			{
				Singleton<VisibilityConditionManager>.Instance.UnsubscribeToConditionChange(new VisibilityConditionManager.ConditionChange(OnConditionChange), conditions[i].condition);
			}
		}

		private void UpdateState(bool force = false)
		{
			bool flag = true;
			for (int i = 0; i < lastStates.Length; i++)
			{
				if (!lastStates[i])
				{
					flag = false;
					break;
				}
			}
			if (flag != lastState || force)
			{
				lastState = flag;
				SetEnabled(flag);
			}
		}

		private void OnConditionChange(VisibilityCondition.Condition condition, bool state)
		{
			int num;
			if (GetConditionIndex(condition, out num))
			{
				lastStates[num] = ((!conditions[num].not) ? state : (!state));
				UpdateState(false);
			}
		}

		private bool GetConditionIndex(VisibilityCondition.Condition condition, out int index)
		{
			index = 0;
			for (int i = 0; i < conditions.Length; i++)
			{
				if (conditions[i].condition == condition)
				{
					index = i;
					return true;
				}
			}
			return false;
		}

		private void SetEnabled(bool enabled)
		{
			bool flag = false;
			if (m_renderer && m_renderer.enabled != enabled)
			{
				flag = true;
				m_renderer.enabled = enabled;
			}
			if (m_collider && m_collider.enabled != enabled)
			{
				flag = true;
				m_collider.enabled = enabled;
			}
			if (flag || !m_renderer)
			{
				int childCount = m_transform.childCount;
				for (int i = 0; i < childCount; i++)
				{
					Transform child = m_transform.GetChild(i);
					Renderer component = child.GetComponent<Renderer>();
					if (component && component.enabled != enabled)
					{
						component.enabled = enabled;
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
