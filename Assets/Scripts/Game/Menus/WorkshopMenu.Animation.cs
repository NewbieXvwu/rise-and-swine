using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public partial class WorkshopMenu
	{
		private void SetMachineAnimation(string newAnimation, bool loop = false, bool queue = false, bool releaseAfterEnd = true)
		{
			if (machineAnimation != null)
			{
				if (queue)
				{
					machineAnimation.State.AddAnimation(0, newAnimation, loop, 0f);
				}
				else
				{
					machineIsLocked = true;
					waitingAnimationToEnd = ((!releaseAfterEnd) ? string.Empty : newAnimation);
					machineAnimation.State.SetAnimation(0, newAnimation, loop);
				}
			}
		}

		private void OnMachineAnimationStart(SpineCompactAnimationState state, int trackIndex)
		{
			if (idleAnimationNames != null && idleAnimationNames.Length > 3)
			{
				bool isEpicIdle = idleAnimationNames[3].Equals(state.ToString());
				if (machineSmokePuffEffect != null)
				{
					if (isEpicIdle)
					{
						machineSmokePuffEffect.Play();
					}
					else
					{
						machineSmokePuffEffect.Stop();
					}
				}
			}
		}

		private void OnMachineAnimationEnd(SpineCompactAnimationState state, int trackIndex)
		{
			if (waitingAnimationToEnd.Equals(state.ToString()))
			{
				machineIsLocked = false;
			}
			if (introAnimationName.Equals(state.ToString()))
			{
				EventManager.Send(new CraftingMachineEvent(WorkshopMenu.CraftingMachineAction.Idle, 0));
			}
		}

		private void SetMachineIdleSound(int index)
		{
			int idleSoundIndex = Mathf.Clamp(index, 0, gameData.commonAudioCollection.machineIdles.Length - 1);
			if (machineIdleLoop == null)
			{
				machineIdleLoop = Singleton<AudioManager>.Instance.SpawnLoopingEffect(gameData.commonAudioCollection.machineIdles[idleSoundIndex], transform);
			}
			else
			{
				AudioSource idleLoopSource = machineIdleLoop.GetComponent<AudioSource>();
				Singleton<AudioManager>.Instance.StopLoopingEffect(idleLoopSource);
				machineIdleLoop = Singleton<AudioManager>.Instance.SpawnLoopingEffect(gameData.commonAudioCollection.machineIdles[idleSoundIndex], transform);
			}
		}

		private void OnAnimationEvent(SpineCompactAnimationState state, int trackIndex, SpineCompactEvent e)
		{
			string eventName = e.Name;
			if (eventName != null)
			{
				if (!(eventName == "Intro_MachineDrop"))
				{
					if (!(eventName == "InsufficientScrap"))
					{
						if (!(eventName == "Reset_Button_Push"))
						{
							if (!(eventName == "LightBulb"))
							{
								if (!(eventName == "Item_Extract"))
								{
									if (eventName == "Item_Drop")
									{
										Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.partCraftedJingle);
									}
								}
								else if (IsAlienMachine)
								{
									Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.craftingSlime);
								}
							}
							else
							{
								Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.lightBulb);
							}
						}
						else
						{
							Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.ejectScrapButton);
						}
					}
					else if (machineCraftEmptyEffect)
					{
						machineCraftEmptyEffect.Play();
					}
				}
				else if (machineDropEffect)
				{
					machineDropEffect.Play();
				}
			}
		}

		private void UpdateLiquidTank(float currentScrap, float requiredScrap, bool quick = false)
		{
			float fillFraction = currentScrap / requiredScrap;
			float fillHeight = maxFill * fillFraction;
			Vector3 targetLocalPosition = liquidFillOverride.localPosition;
			targetLocalPosition.y = fillHeight;
			if (quick)
			{
				liquidFillOverride.localPosition = targetLocalPosition;
			}
			else
			{
				StartCoroutine(CoroutineRunner.MoveObject(liquidFillOverride, targetLocalPosition, 1f, true));
			}
		}

		private void UpdateAlienPartSilhouette()
		{
			if (!AlienCustomizationManager.Initialized)
			{
				return;
			}
			if (!AlienCustomizationManager.HasCraftableItems)
			{
				nextAlienPartIcon.ClearSprite();
				checkMark.SetActive(true);
				return;
			}
			checkMark.SetActive(false);
			BasePart nextAlienPart;
			if (AlienCustomizationManager.GetNextUnlockable(out nextAlienPart))
			{
				string iconId = nextAlienPart.m_constructionIconSprite.Id;
				SpriteData iconSpriteData = Singleton<RuntimeSpriteDatabase>.Instance.Find(iconId);
				nextAlienPartIcon.SetSprite(nextAlienPart.m_constructionIconSprite.gameObject);
			}
			else
			{
				nextAlienPartIcon.ClearSprite();
			}
		}
	}
}
