using UnityEngine;

namespace RiseAndSwine.Messages
{
	// The messages the game sends with MessageDispatch. Each one used to be a
	// SendMessage string; the method names are unchanged, so MethodCaller and
	// PullButton data that name these methods keep working.

	// LightTrigger: a collider is inside a point light or a light beam. Sent every
	// physics step from OnTriggerEnter/OnTriggerStay.
	public interface ILightReceiver
	{
		void Lit();
	}

	// The text of a TextMesh changed. Sent with TextUpdatedMessage, which decides
	// which of the two interfaces receive it.
	public interface ITextUpdatedReceiver
	{
		void TextUpdated();
	}

	// textObject is the object whose text changed.
	public interface ITextObjectUpdatedReceiver
	{
		void TextUpdated(GameObject textObject);
	}

	// LevelLoader: the object's prefab overrides from the level data have been
	// applied. Sent while the level is being read, before the next object loads.
	public interface IDataLoadedReceiver
	{
		void OnDataLoaded();
	}

	// VerticalScrollButton: the button was tapped without dragging the list.
	public interface IVerticalScrollButtonReceiver
	{
		void VerticalScrollButtonActivate();
	}

	// ResourceBarItem: the item was shown, hidden, enabled or disabled. sender is
	// the item's GameObject.
	public interface IShowButtonReceiver
	{
		void OnShowButton(GameObject sender);
	}

	public interface IHideButtonReceiver
	{
		void OnHideButton(GameObject sender);
	}

	public interface IEnableButtonReceiver
	{
		void OnEnableButton(GameObject sender);
	}

	public interface IDisableButtonReceiver
	{
		void OnDisableButton(GameObject sender);
	}
}
