#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Play mode check of TextMeshLocale's owned LocalizationReloaded
	/// subscription (owner-scoped event subscriptions note), for
	/// TextMeshLocaleTests, which lives in an asmdef and calls it through
	/// reflection. It needs a Localizer, not the game: with none in the
	/// session it makes one and removes it again.
	/// </summary>
	public static class TextMeshLocaleTestSupport
	{
		/// <summary>
		/// A text initialised through RefreshTranslation on an inactive object
		/// and destroyed without ever being active gets no OnDestroy, so only
		/// its owner ends its subscription: the next language change must not
		/// reach it, must not throw, and must still reach the handlers
		/// connected after it. Adds what went wrong to errors and leaves
		/// nothing connected and no object behind.
		/// </summary>
		public static IEnumerator CheckTextNeverActive(List<string> errors)
		{
			GameObject madeLocalizer = null;
			Localizer localizer = Singleton<Localizer>.Instance;
			if (localizer == null)
			{
				madeLocalizer = new GameObject("TextMeshLocale check localizer");
				localizer = madeLocalizer.AddComponent<Localizer>();
			}
			int ownedBefore = OwnedEventTestSupport.OwnedEntries<LocalizationReloaded>();
			var holder = new GameObject("TextMeshLocale never active");
			holder.SetActive(false);
			holder.AddComponent<TextMeshPro>();
			TextMeshLocale text = holder.AddComponent<TextMeshLocale>();
			bool reached = false;
			EventManager.OnEvent<LocalizationReloaded> later = data => reached = true;
			try
			{
				text.RefreshTranslation();
				int owned = OwnedEventTestSupport.OwnedEntries<LocalizationReloaded>() - ownedBefore;
				if (owned != 1)
				{
					errors.Add($"RefreshTranslation on an inactive text connected {owned} owned handlers, expected 1");
				}
				EventManager.Connect(later);
				// The way a scene unload ends it: destroyed, never having been active.
				Object.Destroy(holder);
				yield return null;
				if (holder)
				{
					errors.Add("the inactive text was not destroyed");
				}
				try
				{
					EventManager.Send(new LocalizationReloaded(localizer.CurrentLocale));
				}
				catch (Exception exception)
				{
					errors.Add($"the language change after the text was destroyed threw {exception.GetType().Name}: {exception.Message}");
				}
				if (!reached)
				{
					errors.Add("the language change did not reach the handler connected after the destroyed text");
				}
				// Fewer than before is fine: the send also drops the entries of
				// other texts destroyed earlier in the session.
				owned = OwnedEventTestSupport.OwnedEntries<LocalizationReloaded>() - ownedBefore;
				if (owned > 0)
				{
					errors.Add($"{owned} owned handlers of the destroyed text are left on the bus after the language change");
				}
			}
			finally
			{
				EventManager.Disconnect(later);
				if (holder)
				{
					Object.Destroy(holder);
				}
				if (madeLocalizer)
				{
					Object.Destroy(madeLocalizer);
				}
			}
		}
	}
}
#endif
