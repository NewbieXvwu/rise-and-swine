using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using RiseAndSwine.Construction;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Replay
{
	// What the SimHost tells a controller about an attempt, all read-only: the
	// per-frame state, the full description of the level and the generic query.
	// Every record is one JSON object with a "kind" and, for things in the
	// level, a stable "id" (SimIds). Positions are world units in the game plane
	// (z is depth), velocities units per second, angles degrees, rotations
	// quaternions [x, y, z, w], times seconds.
	internal sealed class SimWorld
	{
		private static readonly HashSet<string> s_mutatingProperties = new(StringComparer.Ordinal)
		{
			// Engine getters that instantiate a copy of a shared asset.
			"material", "materials", "mesh",
		};

		// The assemblies whose components describe reports: the game's and the
		// third-party terrain and curves the level data places, which were
		// compiled into the game's assembly until they got their own.
		private static readonly Assembly[] s_describedAssemblies =
		{
			typeof(SimWorld).Assembly, typeof(e2dTerrain).Assembly, typeof(MentalTools.BezierCurve).Assembly,
		};

		private readonly SimAttempt m_attempt;

		public SimWorld(SimAttempt attempt)
		{
			m_attempt = attempt;
		}

		private SimIds Ids => m_attempt.Ids;
		private LevelManager Manager => m_attempt.Manager;

		// The running part with this id, or null with the reason. A plain id
		// ("part:<x>,<y>:<type>") also names a numbered part when it is the only
		// live one left of its cell and type (its partner balloon has popped).
		public BasePart FindPart(string id, out string problem)
		{
			var parts = RunningParts().ToList();
			var part = parts.FirstOrDefault(candidate => Ids.RunningPartId(candidate) == id);
			var shared = parts.Where(candidate => Ids.RunningPartId(candidate).StartsWith(id + ":", StringComparison.Ordinal)).ToList();
			if (part == null && shared.Count == 1)
			{
				part = shared[0];
			}
			problem = part != null ? null : shared.Count > 1 ?
				$"{shared.Count} running parts share {id}; name one: {string.Join(", ", shared.Select(Ids.RunningPartId))}." :
				$"No part {id} in the running contraption.";
			return part;
		}

		// The per-frame state. The filter can name kinds, ids (or id prefixes
		// ending in "*") and fields; "kind" and "id" are always kept.
		public JArray State(JObject filter)
		{
			var kinds = Strings(filter?["kinds"]);
			var ids = Strings(filter?["ids"]);
			var fields = Strings(filter?["fields"]);
			var records = new List<JObject>();
			if (Wants(kinds, "frame"))
			{
				records.Add(FrameRecord());
			}
			if (Wants(kinds, "part"))
			{
				records.AddRange(RunningParts().Select(part => PartRecord(part, false)));
			}
			if (Wants(kinds, "body"))
			{
				records.AddRange(LevelBodies().Select(BodyRecord));
			}
			if (Wants(kinds, "collectable") || Wants(kinds, "goal") || Wants(kinds, "trigger"))
			{
				records.AddRange(SceneComponents<Goal>().Select(GoalRecord).Where(record => Wants(kinds, (string)record["kind"])));
			}
			if (Wants(kinds, "challenge"))
			{
				records.AddRange(m_attempt.Challenges().Cast<JObject>().Select(challenge =>
				{
					var record = new JObject { ["kind"] = "challenge", ["id"] = $"challenge:{challenge["number"]}" };
					record.Merge(challenge);
					return record;
				}));
			}
			return Filter(records, ids, fields);
		}

		private static List<string> Strings(JToken token)
		{
			return token == null || token.Type == JTokenType.Null ? null : token.Values<string>().ToList();
		}

		private static bool Wants(List<string> kinds, string kind) => kinds == null || kinds.Contains(kind);

		// Parts are reported by their old enum member name (I2-5g of the resource
		// IDs note keeps the replay output as it was).
		internal static string PartName(ResourceId partId) => LegacyPartIds.SaveName(partId).ToString();

		private static JArray Filter(List<JObject> records, List<string> ids, List<string> fields)
		{
			var result = new JArray();
			foreach (var record in records)
			{
				string id = (string)record["id"];
				if (ids != null && !ids.Any(wanted => wanted.EndsWith("*", StringComparison.Ordinal) ?
					id != null && id.StartsWith(wanted.Substring(0, wanted.Length - 1), StringComparison.Ordinal) : wanted == id))
				{
					continue;
				}
				if (fields != null)
				{
					foreach (var property in record.Properties().ToList())
					{
						if (property.Name != "kind" && property.Name != "id" && !fields.Contains(property.Name))
						{
							property.Remove();
						}
					}
				}
				result.Add(record);
			}
			return result;
		}

		private JObject FrameRecord()
		{
			var running = m_attempt.Running;
			return new JObject
			{
				["kind"] = "frame",
				["id"] = "frame",
				["frame"] = m_attempt.Frame,
				["timeElapsed"] = Manager.TimeElapsed,
				["time"] = Time.time,
				["gameState"] = Manager.gameState.ToString(),
				["completed"] = Manager.HasCompleted,
				["completionTime"] = Manager.CompletionTime,
				["movementStopped"] = running ? (JToken)running.IsMovementStopped() : null,
				["broken"] = running ? (JToken)running.IsBroken() : null,
				["partsInGoal"] = new JArray(Manager.PartsInGoal.Select(PartName)),
				["hash"] = m_attempt.Hashes.Count == 0 ? null : m_attempt.Hashes[m_attempt.Hashes.Count - 1].ToString("x16"),
				["ended"] = m_attempt.EndReason,
			};
		}

		public JObject PartRecord(BasePart part, bool isProto)
		{
			var body = part.GetComponent<Rigidbody>();
			var pig = isProto || !m_attempt.Running ? null : m_attempt.Running.FindPig();
			var record = new JObject
			{
				["kind"] = "part",
				["id"] = isProto ? SimIds.PartId(part, true) : Ids.RunningPartId(part),
				["object"] = Ids.GameObjectId(part.gameObject),
				["type"] = part.m_partType.ToString(),
				["class"] = part.GetType().Name,
				["grid"] = new JArray(part.m_coordX, part.m_coordY),
				["tier"] = part.m_partTier.ToString(),
				["active"] = part.gameObject.activeInHierarchy,
				["position"] = Ids.Value(part.transform.position),
				["rotation"] = Ids.Value(part.transform.rotation),
				["angle"] = part.transform.eulerAngles.z,
				["linearVelocity"] = body ? Ids.Value(body.linearVelocity) : null,
				["angularVelocity"] = body ? Ids.Value(body.angularVelocity) : null,
				["enabled"] = part.IsEnabled(),
				["canBeEnabled"] = part.CanBeEnabled(),
				["powered"] = part.IsPowered(),
				["engine"] = part.IsEngine(),
				["onOffToggle"] = part.HasOnOffToggle(),
				["direction"] = part.EffectDirection().ToString(),
				["component"] = part.ConnectedComponent,
				["connectedToPig"] = pig != null && part.ConnectedComponent == pig.ConnectedComponent,
				["interactiveRadius"] = part.m_interactiveRadius,
			};
			switch (part)
			{
				case Balloon balloon:
					record["popped"] = balloon.m_popped;
					break;
				case Sandbag sandbag:
					record["attached"] = sandbag.IsAttached();
					break;
			}
			return record;
		}

		// The running contraption's parts; none once the game has gone back to
		// building and removed it.
		private IEnumerable<BasePart> RunningParts()
		{
			var running = m_attempt.Running;
			return running ? running.Parts.Where(part => part) : Enumerable.Empty<BasePart>();
		}

		private IEnumerable<Rigidbody> LevelBodies()
		{
			return SceneComponents<Rigidbody>().Where(body => !body.GetComponentInParent<Contraption>(true));
		}

		private JObject BodyRecord(Rigidbody body)
		{
			return new JObject
			{
				["kind"] = "body",
				["id"] = Ids.Id(body.gameObject),
				["active"] = body.gameObject.activeInHierarchy,
				["position"] = Ids.Value(body.position),
				["rotation"] = Ids.Value(body.rotation),
				["linearVelocity"] = Ids.Value(body.linearVelocity),
				["angularVelocity"] = Ids.Value(body.angularVelocity),
				["sleeping"] = body.IsSleeping(),
				["kinematic"] = body.isKinematic,
			};
		}

		private JObject GoalRecord(Goal goal)
		{
			var collectable = goal as Collectable;
			var record = new JObject
			{
				// GoalBox is the level's goal; other Goal triggers (TNT boxes, desserts)
				// are "trigger" records.
				["kind"] = goal is Collectable ? "collectable" : goal is GoalBox ? "goal" : "trigger",
				["id"] = Ids.Id(goal.gameObject),
				["class"] = goal.GetType().Name,
				["active"] = goal.gameObject.activeInHierarchy,
				["position"] = Ids.Value(goal.transform.position),
			};
			if (collectable != null)
			{
				record["collected"] = collectable.collected;
				var challenge = Manager.Challenges.OfType<WaypointChallenge>().FirstOrDefault(waypoint => waypoint.m_target == collectable);
				record["challenge"] = challenge ? (JToken)challenge.ChallengeNumber : null;
			}
			record["volumes"] = new JArray(goal.GetComponentsInChildren<Collider>(true).Select(collider => Ids.Id(collider)));
			return record;
		}

		private IEnumerable<T> SceneComponents<T>() where T : Component
		{
			return m_attempt.Scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));
		}

		// Everything the physics and the goal logic see, one record per line.
		public IEnumerable<JObject> Describe(List<string> kinds)
		{
			if (Wants(kinds, "level"))
			{
				yield return LevelRecord();
			}
			if (Wants(kinds, "frame"))
			{
				yield return FrameRecord();
			}
			if (Wants(kinds, "blueprint"))
			{
				int index = 0;
				foreach (var data in m_attempt.Dataset.ContraptionDatasetList)
				{
					yield return new JObject
					{
						["kind"] = "blueprint",
						["id"] = $"blueprint:{index++}",
						["part"] = SimIds.PartId(data.x, data.y, (BasePart.PartType)data.partType, false),
						["grid"] = new JArray(data.x, data.y),
						["type"] = ((BasePart.PartType)data.partType).ToString(),
						["customPartIndex"] = data.customPartIndex,
						["rotation"] = data.rot,
						["flipped"] = data.flipped,
					};
				}
			}
			if (Wants(kinds, "part"))
			{
				foreach (var part in RunningParts())
				{
					yield return PartRecord(part, false);
				}
			}
			if (Wants(kinds, "gadget"))
			{
				foreach (var button in Manager.InGameGUI.FlightMenu.ButtonList.Buttons.Where(button => button))
				{
					yield return new JObject
					{
						["kind"] = "gadget",
						["id"] = Ids.Id(button.gameObject),
						["partType"] = button.m_partType.ToString(),
						["direction"] = button.m_direction.ToString(),
						["tier"] = button.m_partTier.ToString(),
						["shown"] = button.Enabled && button.gameObject.activeInHierarchy,
						["placementOrder"] = button.PlacementOrder,
					};
				}
			}
			if (Wants(kinds, "challenge"))
			{
				foreach (var challenge in Manager.Challenges.OrderBy(challenge => challenge.ChallengeNumber))
				{
					yield return new JObject
					{
						["kind"] = "challenge",
						["id"] = $"challenge:{challenge.ChallengeNumber}",
						["number"] = challenge.ChallengeNumber,
						["type"] = challenge.Type.ToString(),
						["class"] = challenge.GetType().Name,
						["object"] = Ids.Id(challenge.gameObject),
						["timeLimit"] = challenge.TimeLimit(),
						["completed"] = challenge.IsCompleted(),
						["fields"] = Ids.Fields(challenge),
					};
				}
			}
			if (Wants(kinds, "goal") || Wants(kinds, "collectable") || Wants(kinds, "trigger"))
			{
				foreach (var goal in SceneComponents<Goal>())
				{
					var record = GoalRecord(goal);
					if (Wants(kinds, (string)record["kind"]))
					{
						yield return record;
					}
				}
			}
			if (Wants(kinds, "camera"))
			{
				var camera = Camera.main;
				yield return new JObject
				{
					["kind"] = "camera",
					["id"] = Ids.Id(camera.gameObject),
					["orthographic"] = camera.orthographic,
					["orthographicSize"] = camera.orthographicSize,
					["fieldOfView"] = camera.fieldOfView,
					["aspect"] = camera.aspect,
					["position"] = Ids.Value(camera.transform.position),
					["limits"] = Manager.CurrentCameraLimits != null ? Ids.Fields(Manager.CurrentCameraLimits) : null,
				};
			}
			if (Wants(kinds, "physics"))
			{
				yield return PhysicsRecord();
			}
			var objects = m_attempt.Scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject).ToList();
			foreach (var gameObject in objects)
			{
				string objectId = Ids.GameObjectId(gameObject);
				if (Wants(kinds, "object"))
				{
					yield return new JObject
					{
						["kind"] = "object",
						["id"] = objectId,
						["name"] = gameObject.name,
						["parent"] = gameObject.transform.parent ? Ids.GameObjectId(gameObject.transform.parent.gameObject) : null,
						["active"] = gameObject.activeInHierarchy,
						["activeSelf"] = gameObject.activeSelf,
						["layer"] = LayerMask.LayerToName(gameObject.layer),
						["tag"] = gameObject.tag,
						["position"] = Ids.Value(gameObject.transform.position),
						["rotation"] = Ids.Value(gameObject.transform.rotation),
						["lossyScale"] = Ids.Value(gameObject.transform.lossyScale),
						["localPosition"] = Ids.Value(gameObject.transform.localPosition),
						["localRotation"] = Ids.Value(gameObject.transform.localRotation),
						["localScale"] = Ids.Value(gameObject.transform.localScale),
						["components"] = new JArray(gameObject.GetComponents<Component>().Where(c => c).Select(c => c.GetType().Name)),
					};
				}
				foreach (var component in gameObject.GetComponents<Component>())
				{
					if (!component)
					{
						continue;
					}
					switch (component)
					{
						case Collider collider when Wants(kinds, "collider"):
							yield return ColliderRecord(collider);
							break;
						case Rigidbody body when Wants(kinds, "rigidbody"):
							yield return RigidbodyRecord(body);
							break;
						case Joint joint when Wants(kinds, "joint"):
							yield return EngineRecord("joint", joint);
							break;
						case MonoBehaviour behaviour when Wants(kinds, "component") && !SimIds.IsEngineType(behaviour.GetType()) &&
							Array.IndexOf(s_describedAssemblies, behaviour.GetType().Assembly) >= 0:
							yield return new JObject
							{
								["kind"] = "component",
								["id"] = Ids.Id(behaviour) == objectId ? objectId + "#" + behaviour.GetType().Name : Ids.Id(behaviour),
								["object"] = objectId,
								["type"] = behaviour.GetType().Name,
								["enabled"] = behaviour.enabled,
								["fields"] = Ids.Fields(behaviour),
							};
							break;
					}
				}
			}
		}

		private JObject LevelRecord()
		{
			return new JObject
			{
				["kind"] = "level",
				["id"] = "level",
				["level"] = m_attempt.Level,
				["blueprint"] = m_attempt.Blueprint,
				["seed"] = m_attempt.Seed,
				["scene"] = m_attempt.Scene.name,
				// Every loaded scene: the host's staging scene and the attempt's.
				["loadedScenes"] = new JArray(Enumerable.Range(0, SceneManager.sceneCount).Select(index => SceneManager.GetSceneAt(index).name)),
				["timestep"] = Time.fixedDeltaTime,
				["units"] = "world units, seconds, degrees; rotations are quaternions [x, y, z, w]",
				["startingPosition"] = Ids.Value(Manager.StartingPosition),
				["pigStartPosition"] = Ids.Value(Manager.PigStartPosition),
				["goalPosition"] = Manager.GoalPosition ? Ids.Value(Manager.GoalPosition.position) : null,
				["eggRequired"] = Manager.EggRequired,
				["pumpkinRequired"] = Manager.PumpkinRequired,
				["timeLimit"] = Manager.TimeLimit,
				["darkLevel"] = Manager.IsDarkLevel,
				["grid"] = new JObject { ["xMin"] = Manager.GridXMin, ["xMax"] = Manager.GridXMax, ["width"] = Manager.GridWidth, ["height"] = Manager.GridHeight },
			};
		}

		private JObject PhysicsRecord()
		{
			var ignored = new JArray();
			for (int a = 0; a < 32; a++)
			{
				for (int b = a; b < 32; b++)
				{
					if (Physics.GetIgnoreLayerCollision(a, b) && LayerMask.LayerToName(a).Length != 0 && LayerMask.LayerToName(b).Length != 0)
					{
						ignored.Add(new JArray(LayerMask.LayerToName(a), LayerMask.LayerToName(b)));
					}
				}
			}
			return new JObject
			{
				["kind"] = "physics",
				["id"] = "physics",
				["gravity"] = Ids.Value(Physics.gravity),
				["defaultContactOffset"] = Physics.defaultContactOffset,
				["bounceThreshold"] = Physics.bounceThreshold,
				["sleepThreshold"] = Physics.sleepThreshold,
				["defaultSolverIterations"] = Physics.defaultSolverIterations,
				["defaultSolverVelocityIterations"] = Physics.defaultSolverVelocityIterations,
				["defaultMaxAngularSpeed"] = Physics.defaultMaxAngularSpeed,
				["ignoredLayerPairs"] = ignored,
			};
		}

		private JObject ColliderRecord(Collider collider)
		{
			var material = collider.sharedMaterial;
			var transform = collider.transform;
			var record = new JObject
			{
				["kind"] = "collider",
				["id"] = Ids.Id(collider),
				["object"] = Ids.GameObjectId(collider.gameObject),
				["type"] = collider.GetType().Name,
				["enabled"] = collider.enabled && collider.gameObject.activeInHierarchy,
				["isTrigger"] = collider.isTrigger,
				["layer"] = LayerMask.LayerToName(collider.gameObject.layer),
				["attachedRigidbody"] = collider.attachedRigidbody ? Ids.Id(collider.attachedRigidbody.gameObject) : null,
				["contactOffset"] = collider.contactOffset,
				["material"] = material ? new JObject
				{
					["name"] = material.name,
					["dynamicFriction"] = material.dynamicFriction,
					["staticFriction"] = material.staticFriction,
					["bounciness"] = material.bounciness,
					["frictionCombine"] = material.frictionCombine.ToString(),
					["bounceCombine"] = material.bounceCombine.ToString(),
				} : null,
				["localToWorld"] = Ids.Value(transform.localToWorldMatrix),
				["bounds"] = Ids.Value(collider.bounds),
			};
			switch (collider)
			{
				case BoxCollider box:
					record["center"] = Ids.Value(box.center);
					record["size"] = Ids.Value(box.size);
					var corners = new JArray();
					for (int i = 0; i < 8; i++)
					{
						var corner = box.center + Vector3.Scale(box.size * 0.5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
						corners.Add(Ids.Value(transform.TransformPoint(corner)));
					}
					record["worldCorners"] = corners;
					break;
				case SphereCollider sphere:
					record["center"] = Ids.Value(sphere.center);
					record["radius"] = sphere.radius;
					record["worldCenter"] = Ids.Value(transform.TransformPoint(sphere.center));
					var scale = transform.lossyScale;
					record["worldRadius"] = sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
					break;
				case CapsuleCollider capsule:
					record["center"] = Ids.Value(capsule.center);
					record["radius"] = capsule.radius;
					record["height"] = capsule.height;
					record["direction"] = capsule.direction;
					break;
				case MeshCollider meshCollider:
					var mesh = meshCollider.sharedMesh;
					record["convex"] = meshCollider.convex;
					record["mesh"] = mesh ? mesh.name : null;
					record["readable"] = mesh && mesh.isReadable;
					if (mesh && mesh.isReadable)
					{
						record["worldVertices"] = new JArray(mesh.vertices.Select(vertex => Ids.Value(transform.TransformPoint(vertex))));
						record["triangles"] = new JArray(mesh.triangles);
					}
					break;
				default:
					record["properties"] = EngineProperties(collider, typeof(Collider));
					break;
			}
			return record;
		}

		private JObject RigidbodyRecord(Rigidbody body)
		{
			return new JObject
			{
				["kind"] = "rigidbody",
				["id"] = Ids.Id(body),
				["object"] = Ids.GameObjectId(body.gameObject),
				["mass"] = body.mass,
				["linearDamping"] = body.linearDamping,
				["angularDamping"] = body.angularDamping,
				["useGravity"] = body.useGravity,
				["isKinematic"] = body.isKinematic,
				["constraints"] = body.constraints.ToString(),
				["interpolation"] = body.interpolation.ToString(),
				["collisionDetectionMode"] = body.collisionDetectionMode.ToString(),
				["centerOfMass"] = Ids.Value(body.centerOfMass),
				["worldCenterOfMass"] = Ids.Value(body.worldCenterOfMass),
				["inertiaTensor"] = Ids.Value(body.inertiaTensor),
				["inertiaTensorRotation"] = Ids.Value(body.inertiaTensorRotation),
				["maxAngularVelocity"] = body.maxAngularVelocity,
				["maxDepenetrationVelocity"] = body.maxDepenetrationVelocity,
				["solverIterations"] = body.solverIterations,
				["solverVelocityIterations"] = body.solverVelocityIterations,
				["sleepThreshold"] = body.sleepThreshold,
				["position"] = Ids.Value(body.position),
				["rotation"] = Ids.Value(body.rotation),
				["linearVelocity"] = Ids.Value(body.linearVelocity),
				["angularVelocity"] = Ids.Value(body.angularVelocity),
				["sleeping"] = body.IsSleeping(),
			};
		}

		private JObject EngineRecord(string kind, Component component)
		{
			return new JObject
			{
				["kind"] = kind,
				["id"] = Ids.Id(component),
				["object"] = Ids.GameObjectId(component.gameObject),
				["type"] = component.GetType().Name,
				["properties"] = EngineProperties(component, typeof(Component)),
			};
		}

		// The public engine properties of a physics component, from its own type
		// down to (not including) `stop`.
		private JObject EngineProperties(Component component, Type stop)
		{
			var result = new JObject();
			for (Type type = component.GetType(); type != null && type != stop && SimIds.IsEngineType(type); type = type.BaseType)
			{
				foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
				{
					if (!property.CanRead || property.GetIndexParameters().Length != 0 || s_mutatingProperties.Contains(property.Name) ||
						property.IsDefined(typeof(ObsoleteAttribute), true) || result.ContainsKey(property.Name))
					{
						continue;
					}
					result[property.Name] = Ids.Value(property.GetValue(component), 1);
				}
			}
			return result;
		}

		// The value at a member path below an object id: fields of game types
		// (private ones too), public properties of engine types, "#Type" for a
		// component of the current object's GameObject and "[i]" for an element.
		// Game-code property getters are not called.
		public JToken Get(string id, string path)
		{
			object current = Resolve(id);
			SimHost.Require(current != null, $"No object {id}.");
			if (string.IsNullOrEmpty(path))
			{
				return current is MonoBehaviour behaviour && !SimIds.IsEngineType(behaviour.GetType()) ? Ids.Fields(behaviour) : Ids.Value(current);
			}
			foreach (string segment in Segments(path))
			{
				SimHost.Require(current != null, $"{id}.{path}: null before {segment}.");
				if (segment.StartsWith("#", StringComparison.Ordinal))
				{
					// Type tests, as `as` was, not Unity's null check: a destroyed
					// GameObject reaches the Require below.
					var gameObject = current is GameObject own ? own : current is Component owner ? owner.gameObject : null;
					SimHost.Require(gameObject, $"{segment} needs a GameObject or component.");
					var component = gameObject.GetComponents<Component>().FirstOrDefault(c => c && c.GetType().Name == segment.Substring(1));
					SimHost.Require(component, $"{Ids.GameObjectId(gameObject)} has no {segment.Substring(1)}.");
					current = component;
				}
				else if (segment.StartsWith("[", StringComparison.Ordinal))
				{
					int index = int.Parse(segment.Substring(1, segment.Length - 2), System.Globalization.CultureInfo.InvariantCulture);
					SimHost.Require(current is IList, $"{segment} needs a list.");
					current = ((IList)current)[index];
				}
				else
				{
					current = Member(current, segment);
				}
			}
			return Ids.Value(current);
		}

		private static IEnumerable<string> Segments(string path)
		{
			foreach (string part in path.Split('.'))
			{
				int bracket = part.IndexOf('[');
				if (bracket > 0)
				{
					yield return part.Substring(0, bracket);
					foreach (string index in part.Substring(bracket).Split(new[] { ']' }, StringSplitOptions.RemoveEmptyEntries))
					{
						yield return index + "]";
					}
				}
				else
				{
					yield return part;
				}
			}
		}

		private static object Member(object current, string name)
		{
			var type = current.GetType();
			var field = SimIds.InstanceFields(type).FirstOrDefault(f => SimIds.FieldName(f) == name);
			if (field != null)
			{
				return field.GetValue(current);
			}
			for (Type engine = type; engine != null; engine = engine.BaseType)
			{
				if (!SimIds.IsEngineType(engine))
				{
					continue;
				}
				var property = engine.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
				if (property != null && property.CanRead && property.GetIndexParameters().Length == 0 && !s_mutatingProperties.Contains(name))
				{
					return property.GetValue(current);
				}
			}
			throw new InvalidOperationException($"{type.Name} has no field {name} (game-code properties are not read; use their field).");
		}

		public object Resolve(string id)
		{
			SimHost.Require(!string.IsNullOrEmpty(id), "An id is required.");
			if (id.StartsWith("challenge:", StringComparison.Ordinal))
			{
				return Manager.Challenges.FirstOrDefault(challenge => $"challenge:{challenge.ChallengeNumber}" == id);
			}
			if (id == "level")
			{
				return Manager;
			}
			string objectId = id;
			string component = null;
			int hash = id.IndexOf('#');
			if (hash >= 0)
			{
				objectId = id.Substring(0, hash);
				component = id.Substring(hash + 1);
			}
			// The running clone can live outside the attempt scene in a player.
			// Resolve a plain part id through the contraption, not the scene search.
			if (component == null && objectId.StartsWith("part:", StringComparison.Ordinal))
			{
				var part = FindPart(objectId, out _);
				if (part != null)
				{
					return part;
				}
				// The clone's scene can differ from the attempt scene in a player.
				var anywhere = Object.FindObjectsByType<BasePart>(FindObjectsInactive.Include, FindObjectsSortMode.None)
					.FirstOrDefault(candidate => candidate && Ids.GameObjectId(candidate.gameObject) == objectId);
				if (anywhere != null)
				{
					return anywhere;
				}
				// In a player the running contraption can already be gone while a
				// cached state record still names its part; the proto is the same
				// blueprint part, so use its id as the last fallback.
				var byPartId = Object.FindObjectsByType<BasePart>(FindObjectsInactive.Include, FindObjectsSortMode.None)
					.FirstOrDefault(candidate => candidate && SimIds.PartId(candidate, false) == objectId);
				if (byPartId != null)
				{
					return byPartId;
				}
			}
			var gameObject = m_attempt.Scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
				.Select(t => t.gameObject).FirstOrDefault(candidate => Ids.GameObjectId(candidate) == objectId);
			if (gameObject == null)
			{
				return null;
			}
			if (component == null)
			{
				var part = gameObject.GetComponent<BasePart>();
				return part && Ids.Id(part) == objectId ? part : gameObject;
			}
			return gameObject.GetComponents<Component>().FirstOrDefault(c => c && Ids.Id(c) == id);
		}
	}

	// The physics-relevant changes the game reports through no event: parts
	// switched on or off, parts that lost their connection to the pig, joints
	// that broke, collectables collected and parts that reached the goal.
	// Recorded as events after each frame, from reads only.
	internal sealed class SimObservers
	{
		private readonly SimAttempt m_attempt;
		private readonly Dictionary<BasePart, (bool enabled, bool connected)> m_parts = new();
		private readonly Dictionary<EntityId, (string id, string body, string connected)> m_joints = new();
		private readonly Dictionary<Collectable, bool> m_collected = new();
		private readonly List<Joint> m_found = new();
		private int m_partsInGoal;

		public SimObservers(SimAttempt attempt)
		{
			m_attempt = attempt;
			Observe(false);
		}

		public void Observe() => Observe(true);

		private void Observe(bool report)
		{
			var running = m_attempt.Running;
			if (!running)
			{
				return;
			}
			var pig = running.FindPig();
			foreach (var part in running.Parts)
			{
				if (!part)
				{
					continue;
				}
				var now = (part.IsEnabled(), pig != null && part.ConnectedComponent == pig.ConnectedComponent);
				if (m_parts.TryGetValue(part, out var before) && report)
				{
					string id = m_attempt.Ids.RunningPartId(part);
					if (before.enabled != now.Item1)
					{
						m_attempt.Record("PartEnabled", new JObject { ["part"] = id, ["enabled"] = now.Item1 });
					}
					if (before.connected && !now.Item2)
					{
						m_attempt.Record("PartDetached", new JObject { ["part"] = id });
					}
				}
				m_parts[part] = now;
			}
			var seen = new HashSet<EntityId>();
			foreach (var root in m_attempt.Scene.GetRootGameObjects())
			{
				root.GetComponentsInChildren(true, m_found);
				foreach (var joint in m_found)
				{
					var key = joint.GetEntityId();
					seen.Add(key);
					m_joints[key] = (m_attempt.Ids.Id(joint), m_attempt.Ids.GameObjectId(joint.gameObject),
						joint.connectedBody ? m_attempt.Ids.GameObjectId(joint.connectedBody.gameObject) : null);
				}
			}
			foreach (var key in m_joints.Keys.Where(key => !seen.Contains(key)).ToList())
			{
				var joint = m_joints[key];
				m_joints.Remove(key);
				if (report)
				{
					m_attempt.Record("JointBroken", new JObject { ["joint"] = joint.id, ["body"] = joint.body, ["connectedBody"] = joint.connected });
				}
			}
			foreach (var collectable in m_attempt.Scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Collectable>(true)))
			{
				if (collectable.collected && m_collected.TryGetValue(collectable, out bool was) && !was && report)
				{
					m_attempt.Record("Collected", new JObject { ["object"] = m_attempt.Ids.Id(collectable.gameObject), ["class"] = collectable.GetType().Name });
				}
				m_collected[collectable] = collectable.collected;
			}
			var inGoal = m_attempt.Manager.PartsInGoal;
			if (inGoal.Count > m_partsInGoal && report)
			{
				m_attempt.Record("PartInGoal", new JObject { ["parts"] = new JArray(inGoal.Skip(m_partsInGoal).Select(SimWorld.PartName)) });
			}
			m_partsInGoal = inGoal.Count;
		}
	}
}
