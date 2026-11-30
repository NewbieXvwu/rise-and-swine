using System;
using UnityEngine;

public class PointLight : BasePart
{
	public override void Awake()
	{
		base.Awake();
		activeSprite.SetActive(activated);
		inactiveSprite.SetActive(!activated);
		lightSource = base.GetComponent<PointLightSource>();
	}

	public override bool CanBeEnabled()
	{
		return true;
	}

	public override bool HasOnOffToggle()
	{
		return true;
	}

	public override bool IsEnabled()
	{
		return activated;
	}

	public override bool IsIntegralPart()
	{
		return false;
	}

	public override bool CanBeEnclosed()
	{
		return true;
	}

	public override void OnDetach()
	{
		base.OnDetach();
	}

	protected override void OnTouch()
	{
		activated = !activated;
		activeSprite.SetActive(activated);
		inactiveSprite.SetActive(!activated);
		if (lightSource)
		{
			lightSource.isEnabled = activated;
		}
		if (base.rigidbody)
		{
			base.rigidbody.WakeUp();
		}
	}

	public GameObject activeSprite;

	public GameObject inactiveSprite;

	protected bool activated;

	protected PointLightSource lightSource;
}
