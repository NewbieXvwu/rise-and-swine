using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class TooltipInfo : MonoBehaviour
	{
		private void Awake()
		{
			if (!useAttachedButton)
			{
				return;
			}
			Button component = transform.GetComponent<Button>();
			if (component == null && transform.parent != null)
			{
				component = transform.parent.GetComponent<Button>();
			}
			if (component != null)
			{
				component.enabled = true;
				component.SetAction(component.ActionOf<TooltipInfoAction>().Set(this));
			}
		}

		public void Show()
		{
			if (tooltip == null)
			{
				GameObject gameObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_tooltipPrefab);
				gameObject.transform.position = transform.position;
				tooltip = gameObject.GetComponent<Tooltip>();
				tooltip.SetLocaleKey(tooltipLocaleKey);
				tooltip.SetTarget((!(tooltipTarget != null)) ? transform : tooltipTarget);
			}
		}

		[SerializeField]
		private bool useAttachedButton;

		[SerializeField]
		private string tooltipLocaleKey = "default";

		[SerializeField]
		private Transform tooltipTarget;

		private Tooltip tooltip;

		// Read by the PlayMode smoke test's SelectionButtonActionCheck, which
		// replays the MethodCaller.SetMethod call Awake made.
		internal bool UsesAttachedButton => useAttachedButton;
	}
}
