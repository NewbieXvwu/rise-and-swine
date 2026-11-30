using System;
using System.Collections.Generic;
using UnityEngine;

public class ResourceBarVisibilityConditions : MonoBehaviour, IShowButtonReceiver, IHideButtonReceiver, IEnableButtonReceiver, IDisableButtonReceiver
{
	private void Start()
	{
		ResourceBarItemCondition resourceBarItemCondition = visibilityConditions;
		resourceBarItemCondition.OnStateChangedEvent = (Action<bool>)Delegate.Combine(resourceBarItemCondition.OnStateChangedEvent, new Action<bool>(OnVisibilityChanged));
		ResourceBarItemCondition resourceBarItemCondition2 = enableConditions;
		resourceBarItemCondition2.OnStateChangedEvent = (Action<bool>)Delegate.Combine(resourceBarItemCondition2.OnStateChangedEvent, new Action<bool>(OnEnableChanged));
		Singleton<ComplexVisibilityManager>.Instance.Subscribe(visibilityConditions, ResourceBar.Instance.IsItemActive(item));
		Singleton<ComplexVisibilityManager>.Instance.Subscribe(enableConditions, ResourceBar.Instance.IsItemEnabled(item));
	}

	private void OnDestroy()
	{
		if (Singleton<ComplexVisibilityManager>.IsInstantiated())
		{
			Singleton<ComplexVisibilityManager>.Instance.Unsubscribe(visibilityConditions);
			Singleton<ComplexVisibilityManager>.Instance.Unsubscribe(enableConditions);
		}
	}

	private void OnVisibilityChanged(bool newState)
	{
		ResourceBar.Instance.ShowItem(item, newState, ResourceBar.Instance.IsItemEnabled(item));
	}

	private void OnEnableChanged(bool newState)
	{
		ResourceBar.Instance.ShowItem(item, ResourceBar.Instance.IsItemActive(item), newState);
	}

	public void OnHideButton(GameObject sender)
	{
		Singleton<ComplexVisibilityManager>.Instance.StateChanged(visibilityConditions, false);
	}

	public void OnShowButton(GameObject sender)
	{
		Singleton<ComplexVisibilityManager>.Instance.StateChanged(visibilityConditions, true);
	}

	public void OnEnableButton(GameObject sender)
	{
		Singleton<ComplexVisibilityManager>.Instance.StateChanged(enableConditions, true);
	}

	public void OnDisableButton(GameObject sender)
	{
		Singleton<ComplexVisibilityManager>.Instance.StateChanged(enableConditions, false);
	}

	[SerializeField]
	private ResourceBarItemCondition visibilityConditions;

	[SerializeField]
	private ResourceBarItemCondition enableConditions;

	[SerializeField]
	private ResourceBar.Item item;

	[Serializable]
	private class ResourceBarItemCondition : IComplexVisibilityObject
	{
		public List<ComplexVisibilityManager.Condition> ShowConditions
		{
			get
			{
				return showConditions;
			}
		}

		public List<ComplexVisibilityManager.Condition> HideConditions
		{
			get
			{
				return hideConditions;
			}
		}

		public void OnStateChanged(bool newState)
		{
			if (OnStateChangedEvent != null)
			{
				OnStateChangedEvent(newState);
			}
		}

		public Action<bool> OnStateChangedEvent;

		[SerializeField]
		private List<ComplexVisibilityManager.Condition> showConditions;

		[SerializeField]
		private List<ComplexVisibilityManager.Condition> hideConditions;
	}
}
