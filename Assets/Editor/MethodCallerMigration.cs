using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Ui;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RiseAndSwine.EditorTools
{
	/// <summary>
	/// Replaces the MethodCaller of a button with a typed PressAction
	/// (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md),
	/// one batch of assets at a time, through Unity's serialization API rather
	/// than by editing YAML. A one-off tool: delete it with the last batch.
	///
	/// Check(batch) only reads, and CheckMigrateInMemory(batch) rewrites copies that
	/// are never saved. Apply(batch) checks the whole batch first and
	/// writes nothing when any site fails; then, for each prefab, it adds the
	/// action component to the button's GameObject, points the button's m_action
	/// at it, empties the MethodCaller and saves the prefab. It lists the assets
	/// in tools/namecheck/migrated-press-actions.txt, where namecheck then
	/// rejects any MethodCaller name, and writes a manifest of every site that
	/// `tools/analysis/methodcaller_inventory.py --verify` checks against the
	/// YAML independently.
	///
	/// From a shell, with no Editor open on the project:
	///   Unity -batchmode -nographics -projectPath &lt;checkout&gt; -logFile &lt;log&gt;
	///     -executeMethod RiseAndSwine.EditorTools.MethodCallerMigration.RunFromCommandLine -pressActionBatch 1 [-pressActionApply]
	/// In the integration Editor (under tools/ci/editor_lock.py):
	///   unity command script eval --project-path &lt;checkout&gt; 'UnityEngine.Debug.Log(RiseAndSwine.EditorTools.MethodCallerMigration.Apply(1) ?? "migrated")'
	/// </summary>
	public static class MethodCallerMigration
	{
		public const string MigratedListPath = "tools/namecheck/migrated-press-actions.txt";

		public const string ManifestFolder = "tools/analysis/press-action-manifests";

		// The batches of the note. Batch 1 is the pilot: plain prefabs whose
		// targets are in the same prefab, one ConfirmationPopup with two kinds,
		// and two sites whose stale stored parameters PrepareCall drops.
		private static readonly string[][] s_batches =
		{
			new[]
			{
				"Assets/Prefab/ContentNotAvailable.prefab",
				"Assets/Resources/prefabs/assetloaderrortext.prefab",
				"Assets/Resources/ui/aboutpage.prefab",
				"Assets/Resources/ui/confirmationpopup.prefab",
				"Assets/Resources/ui/notificationpopup.prefab",
				"Assets/Resources/ui/tutorialpage.prefab",
			},
		};

		// Stored (component, method) pair → action. The types and method names are
		// code (typeof, nameof), so a rename either compiles here too or fails to.
		private static readonly Mapping[] s_mappings =
		{
			Mapping.Of<NotificationPopup, NotificationPopupAction>(nameof(NotificationPopup.Close)),
			Mapping.Of<ConfirmationPopup, ConfirmationPopupAction>(nameof(ConfirmationPopup.DismissDialog), ConfirmationPopupAction.Kind.DismissDialog),
			Mapping.Of<ConfirmationPopup, ConfirmationPopupAction>(nameof(ConfirmationPopup.ExitGame), ConfirmationPopupAction.Kind.ExitGame),
			Mapping.Of<TooltipInfo, TooltipInfoAction>(nameof(TooltipInfo.Show)),
			Mapping.Of<LevelsUnlockDialog, LevelsUnlockDialogAction>(nameof(LevelsUnlockDialog.DismissDialog)),
			Mapping.Of<ButtonCallback, ButtonCallbackAction>(nameof(ButtonCallback.OkButtonPressed)),
		};

		private sealed class Mapping
		{
			public Type TargetType;
			public Type ActionType;
			public string Method;
			// The Kind member's value, or null for an action that calls one method.
			public int? Kind;
			public string KindName;

			public static Mapping Of<TTarget, TAction>(string method) where TTarget : Component where TAction : PressAction
			{
				return new Mapping { TargetType = typeof(TTarget), ActionType = typeof(TAction), Method = method };
			}

			public static Mapping Of<TTarget, TAction>(string method, Enum kind) where TTarget : Component where TAction : PressAction
			{
				Mapping mapping = Of<TTarget, TAction>(method);
				mapping.Kind = Convert.ToInt32(kind);
				mapping.KindName = kind.ToString();
				return mapping;
			}
		}

		private sealed class Site
		{
			public string Asset;
			public Button Owner;
			public string OwnerPath;
			public string StoredComponent;
			public string StoredMethod;
			public int StoredParameters;
			public int EffectiveParameters;
			// Null for a slot without a target object: MethodCaller.Call returns
			// before it calls anything, so it is emptied and gets no action.
			public Mapping Mapping;
			public Component Target;
		}

		[Serializable]
		private sealed class Manifest
		{
			public int Batch;
			public List<ManifestEntry> Sites = new List<ManifestEntry>();
		}

		[Serializable]
		private sealed class ManifestEntry
		{
			public string Asset;
			public string Owner;
			public long OwnerFileId;
			public string Component;
			public string Method;
			public int StoredParameters;
			public int EffectiveParameters;
			// "migrated", or "cleared" for a slot without a target object.
			public string State;
			public string ActionType;
			public string ActionScriptGuid;
			public long ActionFileId;
			public long TargetFileId;
			// The Kind value, or -1 for an action without a Kind.
			public int Kind;
		}

		public static void RunFromCommandLine()
		{
			string[] args = Environment.GetCommandLineArgs();
			int index = Array.IndexOf(args, "-pressActionBatch");
			string error;
			if (index < 0 || index + 1 >= args.Length || !int.TryParse(args[index + 1], out int batch))
			{
				error = "MethodCallerMigration: pass -pressActionBatch <number>";
			}
			else
			{
				error = Array.IndexOf(args, "-pressActionApply") >= 0 ? Apply(batch) : Check(batch);
			}
			if (error != null)
			{
				Debug.LogError(error);
			}
			else
			{
				Debug.Log("MethodCallerMigration: batch passed");
			}
			EditorApplication.Exit(error == null ? 0 : 1);
		}

		/// <summary>Checks a batch without writing anything; null when every site can be migrated.</summary>
		public static string Check(int batch)
		{
			string[] assets = BatchAssets(batch, out string error);
			if (assets == null)
			{
				return error;
			}
			List<string> errors = new List<string>();
			foreach (string asset in assets)
			{
				GameObject root = LoadPrefab(asset, errors);
				if (root != null)
				{
					Plan(asset, root, errors);
				}
			}
			return Report(errors);
		}

		/// <summary>Migrates a batch; null when it did.</summary>
		public static string Apply(int batch)
		{
			string[] assets = BatchAssets(batch, out string error);
			if (assets == null)
			{
				return error;
			}
			error = Check(batch);
			if (error != null)
			{
				return error;
			}
			Manifest manifest = new Manifest { Batch = batch };
			List<string> written = new List<string>();
			string current = null;
			try
			{
				foreach (string asset in assets)
				{
					current = asset;
					Migrate(asset, manifest.Sites, written);
					current = null;
				}
				AppendMigrated(assets);
				Directory.CreateDirectory(ProjectPath(ManifestFolder));
				File.WriteAllText(ProjectPath(ManifestFolder + "/batch-" + batch + ".json"), JsonUtility.ToJson(manifest, true) + "\n", new UTF8Encoding(false));
			}
			catch (Exception e)
			{
				// Migrate records a prefab before its first change that outlives
				// the call, so the failing prefab is listed here too. Reimport
				// it: an edit that never reached SavePrefabAsset would otherwise
				// stay on the loaded asset for a later SaveAssets to write.
				string reimported = "";
				if (current != null)
				{
					try
					{
						AssetDatabase.ImportAsset(current, ImportAssetOptions.ForceUpdate);
						reimported = "\nReimported " + current + " to drop an unsaved edit.";
					}
					catch (Exception reimportError)
					{
						reimported = "\nCould not reimport " + current + ": " + reimportError.Message;
					}
				}
				return "MethodCallerMigration: stopped at " + e.Message
					+ "\nWritten or changed before the failure: " + (written.Count == 0 ? "none" : string.Join(", ", written))
					+ reimported
					+ "\nRestore the written files with git checkout before running it again.";
			}
			return null;
		}

		/// <summary>
		/// Migrates in-memory copies of a batch (the EditMode test): proves the
		/// rewrite leaves bound actions and no site behind, without writing an
		/// asset. Each copy is instantiated below an inactive GameObject created
		/// directly in a preview scene, so no Awake or OnEnable of a game script
		/// runs and a saved active scene is not marked dirty; the holder is
		/// destroyed and the preview scene closed afterwards. Null when it did.
		/// </summary>
		public static string CheckMigrateInMemory(int batch)
		{
			string[] assets = BatchAssets(batch, out string error);
			if (assets == null)
			{
				return error;
			}
			List<string> errors = new List<string>();
			foreach (string asset in assets)
			{
				GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
				if (source == null)
				{
					errors.Add(asset + ": not a prefab");
					continue;
				}
				Scene preview = EditorSceneManager.NewPreviewScene();
				GameObject holder = null;
				try
				{
					// The holder is created directly in the preview scene: a
					// GameObject made with new GameObject starts in the active
					// scene even when it is moved out at once, which can mark a
					// saved interactive scene dirty. The copy is instantiated
					// below the inactive holder, so no Awake, OnEnable or Update
					// of a game script runs on it.
					holder = ObjectFactory.CreateGameObject(preview, HideFlags.None, "MethodCallerMigration check");
					holder.SetActive(false);
					GameObject copy = Object.Instantiate(source, holder.transform);
					copy.name = source.name;
					List<string> planErrors = new List<string>();
					List<Site> sites = Plan(asset, copy, planErrors);
					errors.AddRange(planErrors);
					if (planErrors.Count > 0)
					{
						continue;
					}
					int rewritten = Rewrite(sites).Count(done => done.Action != null);
					if (rewritten != sites.Count(site => site.Mapping != null))
					{
						errors.Add(asset + ": rewrote a different number of sites than it planned");
					}
					if (Plan(asset, copy, errors).Count > 0)
					{
						errors.Add(asset + ": a MethodCaller site is left after the rewrite");
					}
					PressActionAssetChecks.CheckRoot(asset, copy, errors);
				}
				finally
				{
					// ClosePreviewScene alone is not documented to destroy a
					// DontSave object; destroy the holder and its copy here so
					// nothing leaks into the Editor session.
					if (holder != null)
					{
						Object.DestroyImmediate(holder);
					}
					EditorSceneManager.ClosePreviewScene(preview);
				}
			}
			return Report(errors);
		}

		// TEMPORARY diagnostic for PR #316: which step marks the active scene
		// dirty. Each variant runs with a fresh additive untitled scene active.
		public static string DiagnoseDirty()
		{
			StringBuilder trace = new StringBuilder();
			Scene original = SceneManager.GetActiveScene();
			trace.AppendLine("original active scene '" + original.path + "' dirty=" + original.isDirty + " sceneCount=" + SceneManager.sceneCount);
			string[] assets = BatchAssets(1, out _);
			foreach (string variant in new[] { "objectfactory", "new+move", "dontsave+move", "new-in-active" })
			{
				if (SceneManager.sceneCount != 1 || original.path.Length != 0 || original.rootCount != 0)
				{
					trace.AppendLine(variant + ": the active scene is not one empty untitled scene");
					continue;
				}
				Scene probe = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
				original = probe;
				int undoGroup = Undo.GetCurrentGroup();
				List<string> steps = new List<string>();
				void Step(string label)
				{
					steps.Add(label + "=" + (probe.isDirty ? "D" : "c"));
				}
				Step("start");
				try
				{
					foreach (string asset in assets)
					{
						GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
						Scene preview = variant == "new-in-active" ? default : EditorSceneManager.NewPreviewScene();
						Step("newpreview");
						GameObject holder;
						switch (variant)
						{
							case "objectfactory":
								holder = ObjectFactory.CreateGameObject(preview, HideFlags.None, "diag");
								Step("objectfactory");
								holder.SetActive(false);
								break;
							case "dontsave+move":
								holder = EditorUtility.CreateGameObjectWithHideFlags("diag", HideFlags.HideAndDontSave);
								Step("createdontsave");
								holder.SetActive(false);
								Step("setactive");
								SceneManager.MoveGameObjectToScene(holder, preview);
								break;
							default:
								holder = new GameObject("diag");
								Step("newgameobject");
								holder.SetActive(false);
								Step("setactive");
								if (variant == "new+move")
								{
									SceneManager.MoveGameObjectToScene(holder, preview);
								}
								break;
						}
						Step("holderready");
						GameObject copy = Object.Instantiate(source, holder.transform);
						Step("instantiate");
						copy.name = source.name;
						List<string> errors = new List<string>();
						List<Site> sites = Plan(asset, copy, errors);
						Step("plan");
						Rewrite(sites);
						Step("rewrite");
						Plan(asset, copy, errors);
						PressActionAssetChecks.CheckRoot(asset, copy, errors);
						Step("checks");
						Object.DestroyImmediate(holder);
						Step("destroy");
						if (preview.IsValid())
						{
							EditorSceneManager.ClosePreviewScene(preview);
							Step("closepreview");
						}
						steps.Add("|");
					}
				}
				catch (Exception e)
				{
					steps.Add("threw " + e.GetType().Name + ": " + e.Message);
				}
				trace.AppendLine(variant + " (undo group " + undoGroup + " -> " + Undo.GetCurrentGroup() + "): " + string.Join(" ", steps));
				trace.AppendLine("  roots left in the active scene: " + SceneManager.GetActiveScene().rootCount);
			}
			if (SceneManager.sceneCount == 1 && SceneManager.GetActiveScene().path.Length == 0 && SceneManager.GetActiveScene().rootCount == 0)
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			}
			trace.AppendLine("original active scene dirty after=" + SceneManager.GetActiveScene().isDirty);
			return trace.ToString();
		}

		private static string[] BatchAssets(int batch, out string error)
		{
			if (batch < 1 || batch > s_batches.Length)
			{
				error = "MethodCallerMigration: no batch " + batch + " (1 to " + s_batches.Length + ")";
				return null;
			}
			error = null;
			return s_batches[batch - 1];
		}

		private static string Report(List<string> errors)
		{
			return errors.Count == 0 ? null : "MethodCallerMigration: " + errors.Count + " problem(s):\n" + string.Join("\n", errors);
		}

		// The prefab asset of a batch, or null with the reason in errors.
		private static GameObject LoadPrefab(string asset, List<string> errors)
		{
			if (!asset.EndsWith(".prefab", StringComparison.Ordinal))
			{
				// Scenes and nested prefab instances come with the batches that
				// need them (note, batches 3 to 7).
				errors.Add(asset + ": only prefabs can be migrated so far");
				return null;
			}
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
			if (root == null)
			{
				errors.Add(asset + ": not a prefab");
			}
			return root;
		}

		// Every MethodCaller site below root (a prefab asset or a copy of one)
		// with a target or a name, checked; each problem goes to errors as
		// "asset owner: reason".
		private static List<Site> Plan(string asset, GameObject root, List<string> errors)
		{
			List<Site> sites = new List<Site>();
			foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
			{
				if (behaviour == null)
				{
					continue;
				}
				string owner = asset + " " + PressActionAssetChecks.HierarchyPath(behaviour.transform, root.transform);
				if (behaviour is PullButton)
				{
					SerializedProperty method = new SerializedObject(behaviour).FindProperty("methodToCall");
					if (method != null && !string.IsNullOrEmpty(method.stringValue))
					{
						errors.Add(owner + ": PullButton.methodToCall is migrated with batch 7");
					}
					continue;
				}
				SerializedObject serialized = new SerializedObject(behaviour);
				SerializedProperty property = serialized.GetIterator();
				while (property.Next(true))
				{
					if (property.propertyType != SerializedPropertyType.Generic || property.type != nameof(MethodCaller))
					{
						continue;
					}
					Site site = PlanSite(asset, root, behaviour, owner, property, errors);
					if (site != null)
					{
						sites.Add(site);
					}
				}
			}
			return sites;
		}

		private static Site PlanSite(string asset, GameObject root, MonoBehaviour behaviour, string owner, SerializedProperty slot, List<string> errors)
		{
			GameObject target = slot.FindPropertyRelative("m_targetObject").objectReferenceValue as GameObject;
			string component = slot.FindPropertyRelative("m_targetComponent").stringValue ?? "";
			string method = slot.FindPropertyRelative("m_methodToInvoke").stringValue ?? "";
			SerializedProperty parameters = slot.FindPropertyRelative("m_parameters");
			if (target == null && component.Length == 0 && method.Length == 0)
			{
				return null;
			}
			Button button = behaviour as Button;
			if (button == null || slot.propertyPath != "methodToCall")
			{
				errors.Add(owner + ": " + behaviour.GetType().Name + "." + slot.propertyPath + " is not a Button's MethodCaller; only buttons are migrated so far");
				return null;
			}
			if (IsPrefabOverride(button, root))
			{
				errors.Add(owner + ": the button is an override on a nested prefab instance or a prefab variant; only an asset's own buttons are migrated so far");
				return null;
			}
			if (button.Action != null)
			{
				errors.Add(owner + ": the button already has an action and a MethodCaller");
				return null;
			}
			Site site = new Site
			{
				Asset = asset,
				Owner = button,
				OwnerPath = PressActionAssetChecks.HierarchyPath(button.transform, root.transform),
				StoredComponent = component,
				StoredMethod = method,
				StoredParameters = parameters.arraySize,
			};
			if (target == null)
			{
				return site;
			}
			if (component.Length == 0 || method.Length == 0)
			{
				errors.Add(owner + ": the MethodCaller has a target object but no component or method");
				return null;
			}
			string pair = component + "." + method;
			if (!target.transform.IsChildOf(root.transform))
			{
				errors.Add(owner + ": " + pair + " targets an object outside this prefab");
				return null;
			}
			List<Mapping> mappings = s_mappings.Where(m => m.TargetType.Name == component && m.Method == method).ToList();
			if (mappings.Count != 1)
			{
				errors.Add(owner + ": " + pair + " has " + mappings.Count + " mappings; add it to MethodCallerMigration.s_mappings");
				return null;
			}
			Mapping mapping = mappings[0];
			// GetComponent(string) as PrepareCall calls it: the first component
			// with that class name.
			Component found = target.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == component);
			if (found == null)
			{
				errors.Add(owner + ": " + pair + ": " + PressActionAssetChecks.HierarchyPath(target.transform, root.transform) + " has no " + component);
				return null;
			}
			if (IsPrefabOverride(found, root))
			{
				errors.Add(owner + ": " + pair + " targets " + PressActionAssetChecks.HierarchyPath(target.transform, root.transform)
					+ ", which is inside a nested prefab instance or a prefab variant; only an asset's own components are migrated so far");
				return null;
			}
			if (!mapping.TargetType.IsInstanceOfType(found))
			{
				errors.Add(owner + ": " + pair + ": the component is a " + found.GetType().FullName + ", not a " + mapping.TargetType.FullName);
				return null;
			}
			MethodInfo info;
			try
			{
				info = found.GetType().GetMethod(method);
			}
			catch (AmbiguousMatchException)
			{
				errors.Add(owner + ": " + pair + " is overloaded; PrepareCall's GetMethod throws");
				return null;
			}
			if (info == null)
			{
				errors.Add(owner + ": " + pair + " is not a public method; PrepareCall finds none");
				return null;
			}
			// PrepareCall passes one value per parameter of the method and drops
			// the stored entries beyond them. The pilot's actions take none.
			int effective = info.GetParameters().Length;
			if (effective > 0)
			{
				errors.Add(owner + ": " + pair + " takes " + effective + " parameter(s); actions with parameters come with batch 2");
				return null;
			}
			string actionError = CheckActionType(mapping, found);
			if (actionError != null)
			{
				errors.Add(owner + ": " + pair + ": " + actionError);
				return null;
			}
			site.Mapping = mapping;
			site.Target = found;
			site.EffectiveParameters = effective;
			return site;
		}

		// True when the component belongs to a prefab instance nested in the
		// asset, or the asset is a prefab variant: writing an action there, or
		// pointing one at it, writes an override against another asset, which
		// this tool does not do yet. The root checks cover a variant asset; the
		// component checks cover an inherited or added component on a nested
		// instance, whose own source may be null. IsPartOfPrefabInstance is
		// asked about the GameObject because an added component's own
		// m_PrefabInstance is 0; IsAddedComponentOverride names that case too.
		private static bool IsPrefabOverride(Component component, GameObject root)
		{
			return PrefabUtility.GetCorrespondingObjectFromSource(root) != null
				|| PrefabUtility.IsPartOfVariantPrefab(root)
				|| PrefabUtility.GetCorrespondingObjectFromSource(component) != null
				|| PrefabUtility.IsPartOfPrefabInstance(component.gameObject)
				|| PrefabUtility.IsAddedComponentOverride(component)
				|| PrefabUtility.IsPartOfVariantPrefab(component);
		}

		// The action's declared m_target accepts the component, and its Kind
		// agrees with the mapping: the member named after the method it calls.
		private static string CheckActionType(Mapping mapping, Component target)
		{
			const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
			FieldInfo targetField = mapping.ActionType.GetField("m_target", Instance);
			if (targetField == null || !targetField.FieldType.IsInstanceOfType(target))
			{
				return mapping.ActionType.Name + ".m_target cannot hold a " + target.GetType().Name;
			}
			FieldInfo kindField = mapping.ActionType.GetField("m_kind", Instance);
			if ((kindField == null) != (mapping.Kind == null))
			{
				return mapping.ActionType.Name + (kindField == null ? " has no m_kind but the mapping gives a kind" : " has an m_kind but the mapping gives none");
			}
			if (kindField != null)
			{
				if (!kindField.FieldType.IsEnum || !Enum.IsDefined(kindField.FieldType, mapping.Kind.Value))
				{
					return mapping.KindName + " is not a value of " + mapping.ActionType.Name + "." + kindField.FieldType.Name;
				}
				if (mapping.KindName != mapping.Method)
				{
					return "the kind " + mapping.KindName + " is not named after the method " + mapping.Method;
				}
			}
			return null;
		}

		// Migrates one prefab and adds its entries to the manifest; a prefab
		// without a site is left alone.
		private static void Migrate(string asset, List<ManifestEntry> manifest, List<string> written)
		{
			List<string> errors = new List<string>();
			GameObject root = LoadPrefab(asset, errors);
			List<Site> sites = root != null ? Plan(asset, root, errors) : new List<Site>();
			if (errors.Count > 0)
			{
				throw new InvalidOperationException(asset + ": " + string.Join("; ", errors));
			}
			if (sites.Count == 0)
			{
				return;
			}
			// Rewrite mutates the loaded prefab's objects and SavePrefabAsset
			// writes the file; the manifest lookups after it can still throw.
			// The prefab counts as written from here on, so an error report
			// names it and the recovery restores it too.
			written.Add(asset);
			// Edited as an asset, not loaded into a prefab stage, so no
			// [ExecuteInEditMode] game script runs.
			List<(Site Site, PressAction Action)> done = Rewrite(sites);
			PrefabUtility.SavePrefabAsset(root, out bool saved);
			if (!saved)
			{
				throw new InvalidOperationException(asset + ": cannot save the prefab");
			}
			foreach ((Site site, PressAction action) in done)
			{
				manifest.Add(Entry(asset, site, action));
			}
		}

		// Adds each site's action to its button and empties the MethodCaller.
		private static List<(Site Site, PressAction Action)> Rewrite(List<Site> sites)
		{
			List<(Site Site, PressAction Action)> done = new List<(Site, PressAction)>();
			foreach (Site site in sites)
			{
				PressAction action = null;
				if (site.Mapping != null)
				{
					action = (PressAction)site.Owner.gameObject.AddComponent(site.Mapping.ActionType);
					if (action == null)
					{
						throw new InvalidOperationException(site.Asset + " " + site.OwnerPath + ": cannot add " + site.Mapping.ActionType.Name);
					}
					SerializedObject actionObject = new SerializedObject(action);
					Required(actionObject.FindProperty("m_target"), actionObject, site).objectReferenceValue = site.Target;
					if (site.Mapping.Kind != null)
					{
						Required(actionObject.FindProperty("m_kind"), actionObject, site).intValue = site.Mapping.Kind.Value;
					}
					actionObject.ApplyModifiedPropertiesWithoutUndo();
				}
				SerializedObject ownerObject = new SerializedObject(site.Owner);
				Required(ownerObject.FindProperty("m_action"), ownerObject, site).objectReferenceValue = action;
				SerializedProperty slot = Required(ownerObject.FindProperty("methodToCall"), ownerObject, site);
				slot.FindPropertyRelative("m_targetObject").objectReferenceValue = null;
				slot.FindPropertyRelative("m_targetComponent").stringValue = "";
				slot.FindPropertyRelative("m_methodToInvoke").stringValue = "";
				slot.FindPropertyRelative("m_parameters").arraySize = 0;
				ownerObject.ApplyModifiedPropertiesWithoutUndo();
				done.Add((site, action));
			}
			return done;
		}

		private static ManifestEntry Entry(string asset, Site site, PressAction action)
		{
			ManifestEntry entry = new ManifestEntry
			{
				Asset = asset,
				Owner = site.OwnerPath,
				OwnerFileId = LocalFileId(site.Owner),
				Component = site.StoredComponent,
				Method = site.StoredMethod,
				StoredParameters = site.StoredParameters,
				EffectiveParameters = site.EffectiveParameters,
				State = action != null ? "migrated" : "cleared",
				Kind = -1,
			};
			if (action != null)
			{
				entry.ActionType = site.Mapping.ActionType.FullName;
				entry.ActionScriptGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(action)));
				entry.ActionFileId = LocalFileId(action);
				entry.TargetFileId = LocalFileId(site.Target);
				entry.Kind = site.Mapping.Kind ?? -1;
			}
			return entry;
		}

		private static SerializedProperty Required(SerializedProperty property, SerializedObject serialized, Site site)
		{
			if (property == null)
			{
				throw new InvalidOperationException(site.Asset + " " + site.OwnerPath + ": " + serialized.targetObject.GetType().Name + " lacks a serialized field the migration writes");
			}
			return property;
		}

		private static long LocalFileId(Object item)
		{
			if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item, out string _, out long id) || id == 0)
			{
				throw new InvalidOperationException(item.name + ": no file ID after saving");
			}
			return id;
		}

		private static void AppendMigrated(IEnumerable<string> assets)
		{
			string path = ProjectPath(MigratedListPath);
			List<string> lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
			HashSet<string> listed = new HashSet<string>(lines.Select(line => line.Trim()), StringComparer.Ordinal);
			lines.AddRange(assets.Where(asset => !listed.Contains(asset)));
			File.WriteAllText(path, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
		}

		private static string ProjectPath(string relative)
		{
			return Path.Combine(Path.GetDirectoryName(Application.dataPath), relative);
		}
	}
}
