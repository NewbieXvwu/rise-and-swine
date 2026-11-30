using System;
using UnityEngine;

public class VisibilityToggle : MonoBehaviour
{
	private void Awake()
	{
		Enable(isEnabledAtStart);
		if (string.IsNullOrEmpty(gameConfigTitle) || string.IsNullOrEmpty(gameConfigKey) || Singleton<GameConfigurationManager>.Instance == null)
		{
			return;
		}
		if (Singleton<GameConfigurationManager>.Instance.HasData)
		{
			OnDataFetched();
		}
		else
		{
			GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
			instance.OnHasData = (Action)Delegate.Combine(instance.OnHasData, new Action(OnDataFetched));
		}
	}

	private void OnDestroy()
	{
		if (Singleton<GameConfigurationManager>.Instance != null)
		{
			GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
			instance.OnHasData = (Action)Delegate.Remove(instance.OnHasData, new Action(OnDataFetched));
		}
	}

	private void OnDataFetched()
	{
		Enable(Singleton<GameConfigurationManager>.Instance.GetValue<bool>(gameConfigTitle, gameConfigKey));
	}

	private void Enable(bool enable)
	{
		UnityEngine.Debug.LogWarning("VisibilityToggle: " + enable.ToString());
		base.gameObject.SetActive(enable);
	}

	[SerializeField]
	private string gameConfigTitle = string.Empty;

	[SerializeField]
	private string gameConfigKey = string.Empty;

	[SerializeField]
	private bool isEnabledAtStart = true;
}
