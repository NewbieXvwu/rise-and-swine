using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;

public class TextMeshSpriteIcons : MonoBehaviour, ITextUpdatedReceiver
{
	private void Awake()
	{
		Initialize();
	}

	private void Initialize()
	{
		if (initialized)
		{
			return;
		}
		textMesh = GetComponent<TextMesh>();
		if (textMesh == null)
		{
			worldText = GetComponent<TMP_Text>();
			if (worldText != null)
			{
				worldText.OnPreRenderText += ApplyQuadUvs;
			}
		}
		originalText = (textMesh != null) ? textMesh.text : ((worldText != null) ? worldText.text : null);
		initialized = true;
	}

	public void TextUpdated()
	{
		UpdateIcons();
	}

	public void UpdateIcons()
	{
		Initialize();
		if (worldText != null)
		{
			UpdateSprites();
			return;
		}
		if (textMesh == null || string.IsNullOrEmpty(originalText))
		{
			return;
		}
		if (string.IsNullOrEmpty(originalText = textMesh.text))
		{
			return;
		}
		if (!ContainsTag())
		{
			return;
		}
		Renderer component = textMesh.GetComponent<Renderer>();
		textMesh.text = string.Empty;
		bool enabled = component.enabled;
		component.enabled = false;
		string text = originalText;
		RuntimeSpriteDatabase instance = Singleton<RuntimeSpriteDatabase>.Instance;
		List<Material> list = new List<Material>();
		foreach (string text2 in SpriteIconData.Instance.GetTags())
		{
			if (originalText.Contains(text2))
			{
				SpriteIconData.SpriteIcon spriteIcon = SpriteIconData.Instance.GetSpriteIcon(text2);
				SpriteData spriteData = instance.Find(spriteIcon.spriteId);
				Material atlasReference = spriteIcon.atlasReference;
				if (spriteData != null && atlasReference != null)
				{
					int num = -1;
					for (int i = 0; i < list.Count; i++)
					{
						if (list[i] == atlasReference)
						{
							num = i + 1;
						}
					}
					if (num < 0)
					{
						list.Add(atlasReference);
						num = list.Count;
					}
					int num2 = Mathf.FloorToInt(spriteIcon.scale * (float)textMesh.font.fontSize);
					spriteIcon.quad = string.Format("<quad material={5} size={0} x={1:0.000} y={2:0.000} width={3:0.000} height={4:0.000} />", new object[]
					{
						num2,
						spriteData.uv.x,
						spriteData.uv.y,
						spriteData.uv.width,
						spriteData.uv.height,
						num
					});
					text = text.Replace(spriteIcon.tag, spriteIcon.quad);
				}
			}
		}
		if (list.Count > 0)
		{
			Material[] array = new Material[list.Count + 1];
			array[0] = component.sharedMaterials[0];
			int num3 = 1;
			foreach (Material material in list)
			{
				array[num3] = material;
				num3++;
			}
			component.sharedMaterials = array;
		}
		component.enabled = enabled;
		text = " " + text + " ";
		text = text.Replace("  ", " ");
		textMesh.text = text;
	}

	// The same replacement for a text converted to TextMeshPro: each icon tag
	// becomes a TextMeshPro sprite of the same name from the world text icon
	// sprite assets (TMP Settings' default sprite asset and its fallbacks, see
	// WorldTextIconBuilder), sized and placed like the <quad> it replaces.
	private void UpdateSprites()
	{
		if (string.IsNullOrEmpty(originalText) || string.IsNullOrEmpty(originalText = worldText.text) || !ContainsTag())
		{
			return;
		}
		string replaced = originalText;
		RuntimeSpriteDatabase instance = Singleton<RuntimeSpriteDatabase>.Instance;
		foreach (string tag in SpriteIconData.Instance.GetTags())
		{
			if (originalText.Contains(tag))
			{
				SpriteIconData.SpriteIcon spriteIcon = SpriteIconData.Instance.GetSpriteIcon(tag);
				SpriteData spriteData = instance.Find(spriteIcon.spriteId);
				if (spriteData != null && spriteIcon.atlasReference != null)
				{
					replaced = TextMeshSpriteIcons.ReplaceOutsideSprites(replaced, spriteIcon.tag, TextMeshSpriteIcons.SpriteTag(spriteIcon.tag));
					quadUvs[spriteIcon.tag] = TextMeshSpriteIcons.QuadUv(spriteData.uv);
				}
			}
		}
		replaced = " " + replaced + " ";
		replaced = replaced.Replace("  ", " ");
		worldText.text = replaced;
	}

	public static string SpriteTag(string iconTag)
	{
		return "<sprite name=\"" + iconTag + "\">";
	}

	// text.Replace(iconTag, replacement), except inside a sprite tag: a text
	// is converted again whenever it is updated (a dialog reopens), and the
	// "[snout]" of <sprite name="[snout]"> is the sprite's name, not an icon
	// tag. (A <quad> had no tag in it, so the legacy path did not need this.)
	public static string ReplaceOutsideSprites(string text, string iconTag, string replacement)
	{
		var result = new StringBuilder(text.Length);
		int i = 0;
		while (i < text.Length)
		{
			if (string.CompareOrdinal(text, i, "<sprite", 0, 7) == 0)
			{
				int end = text.IndexOf('>', i);
				end = (end < 0) ? text.Length : end + 1;
				result.Append(text, i, end - i);
				i = end;
			}
			else if (string.CompareOrdinal(text, i, iconTag, 0, iconTag.Length) == 0)
			{
				result.Append(replacement);
				i += iconTag.Length;
			}
			else
			{
				result.Append(text[i]);
				i++;
			}
		}
		return result.ToString();
	}

	// The atlas region a <quad> drew: its tag wrote the region with three
	// decimals ("x={1:0.000}"), so the quad sampled the rounded rectangle and
	// was size x rounded width / rounded height wide. The sprite assets carry
	// that width (WorldTextIconBuilder); a sprite's own UVs come from whole
	// atlas pixels, so they are replaced with the rounded ones before the mesh
	// is uploaded.
	public static Rect QuadUv(Rect uv)
	{
		return new Rect(TextMeshSpriteIcons.ThreeDecimals(uv.x), TextMeshSpriteIcons.ThreeDecimals(uv.y), TextMeshSpriteIcons.ThreeDecimals(uv.width), TextMeshSpriteIcons.ThreeDecimals(uv.height));
	}

	private static float ThreeDecimals(float value)
	{
		return float.Parse(value.ToString("0.000", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
	}

	private void ApplyQuadUvs(TMP_TextInfo info)
	{
		for (int i = 0; i < info.characterCount; i++)
		{
			TMP_CharacterInfo character = info.characterInfo[i];
			if (character.elementType != TMP_TextElementType.Sprite || !character.isVisible)
			{
				continue;
			}
			var sprite = character.textElement as TMP_SpriteCharacter;
			if (sprite == null || !quadUvs.TryGetValue(sprite.name, out Rect uv))
			{
				continue;
			}
			Vector4[] uvs = info.meshInfo[character.materialReferenceIndex].uvs0;
			int index = character.vertexIndex;
			uvs[index] = new Vector4(uv.xMin, uv.yMin, uvs[index].z, uvs[index].w);
			uvs[index + 1] = new Vector4(uv.xMin, uv.yMax, uvs[index + 1].z, uvs[index + 1].w);
			uvs[index + 2] = new Vector4(uv.xMax, uv.yMax, uvs[index + 2].z, uvs[index + 2].w);
			uvs[index + 3] = new Vector4(uv.xMax, uv.yMin, uvs[index + 3].z, uvs[index + 3].w);
		}
	}

	private void OnDestroy()
	{
		if (worldText != null)
		{
			worldText.OnPreRenderText -= ApplyQuadUvs;
		}
	}

	private bool ContainsTag()
	{
		if (string.IsNullOrEmpty(originalText))
		{
			return false;
		}
		foreach (string value in SpriteIconData.Instance.GetTags())
		{
			if (originalText.Contains(value))
			{
				return true;
			}
		}
		return false;
	}

	public static void EnsureSpriteIcon(TextMesh[] target)
	{
		if (target == null || target.Length <= 0)
		{
			return;
		}
		for (int i = 0; i < target.Length; i++)
		{
			TextMeshSpriteIcons.EnsureSpriteIcon(target[i]);
		}
	}

	public static void EnsureSpriteIcon(TMP_Text[] target)
	{
		if (target == null || target.Length <= 0)
		{
			return;
		}
		for (int i = 0; i < target.Length; i++)
		{
			TextMeshSpriteIcons.EnsureSpriteIcon(target[i]);
		}
	}

	public static void EnsureSpriteIcon(TMP_Text target)
	{
		if (target == null)
		{
			return;
		}
		TextMeshSpriteIcons textMeshSpriteIcons = target.GetComponent<TextMeshSpriteIcons>();
		if (textMeshSpriteIcons == null)
		{
			textMeshSpriteIcons = target.gameObject.AddComponent<TextMeshSpriteIcons>();
		}
		textMeshSpriteIcons.UpdateIcons();
	}

	public static void EnsureSpriteIcon(TextMesh target)
	{
		if (target == null)
		{
			return;
		}
		TextMeshSpriteIcons textMeshSpriteIcons = target.GetComponent<TextMeshSpriteIcons>();
		if (textMeshSpriteIcons == null)
		{
			textMeshSpriteIcons = target.gameObject.AddComponent<TextMeshSpriteIcons>();
		}
		textMeshSpriteIcons.UpdateIcons();
	}

	private TextMesh textMesh;

	private TMP_Text worldText;

	private readonly Dictionary<string, Rect> quadUvs = new Dictionary<string, Rect>();

	private string originalText;

	private bool initialized;
}
