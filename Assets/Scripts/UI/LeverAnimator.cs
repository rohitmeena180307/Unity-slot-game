using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SlotMachine.UI
{
    /// <summary>
    /// Animates the slot machine cabinet lever by swapping between idle (up) and pulled (down) sprites.
    /// Designed for <c>slot-machine2</c> (up) and <c>slot-machine3</c> (down).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LeverAnimator : MonoBehaviour
    {
        [Tooltip("UI Image rendering the cabinet lever. Falls back to GetComponent<Image>() if unassigned.")]
        [SerializeField] private Image leverImage = null;

        [Tooltip("Idle sprite shown when the lever is up (e.g., slot-machine2).")]
        [SerializeField] private Sprite leverUpSprite = null;

        [Tooltip("Pulled sprite shown when a spin begins (e.g., slot-machine3).")]
        [SerializeField] private Sprite leverDownSprite = null;

        [Tooltip("Duration in seconds the lever remains pulled down before returning to idle.")]
        [Min(0f)]
        [SerializeField] private float holdDownDuration = 0.25f;

        private Coroutine resetCoroutine;

        private void Awake()
        {
            if (leverImage == null)
            {
                leverImage = GetComponent<Image>();
            }

            RestoreIdleSprite();
        }

        private void OnDisable()
        {
            StopResetCoroutine();
            RestoreIdleSprite();
        }

        private void OnValidate()
        {
            if (holdDownDuration < 0f)
            {
                holdDownDuration = 0f;
            }
        }

        /// <summary>
        /// Swaps the lever to its pulled-down sprite for <see cref="holdDownDuration"/> seconds,
        /// then cleanly returns to the idle up sprite. Safe to call repeatedly mid-animation.
        /// </summary>
        public void PlayPullAnimation()
        {
            if (leverImage == null)
            {
                leverImage = GetComponent<Image>();
            }

            if (leverImage == null)
            {
                return;
            }

            // Cancel any in-flight reset so rapid spins restart the hold window cleanly.
            StopResetCoroutine();

            if (leverDownSprite != null)
            {
                leverImage.sprite = leverDownSprite;
            }

            if (!isActiveAndEnabled || holdDownDuration <= 0f)
            {
                RestoreIdleSprite();
                return;
            }

            resetCoroutine = StartCoroutine(HoldAndResetRoutine());
        }

        private IEnumerator HoldAndResetRoutine()
        {
            yield return new WaitForSeconds(holdDownDuration);
            RestoreIdleSprite();
            resetCoroutine = null;
        }

        private void StopResetCoroutine()
        {
            if (resetCoroutine != null)
            {
                StopCoroutine(resetCoroutine);
                resetCoroutine = null;
            }
        }

        private void RestoreIdleSprite()
        {
            if (leverImage != null && leverUpSprite != null)
            {
                leverImage.sprite = leverUpSprite;
            }
        }
    }
}
