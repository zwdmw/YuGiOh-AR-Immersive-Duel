using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using DG.Tweening;
using UnityEngine.EventSystems;

namespace MDPro3.UI
{
    public class SelectionToggle_ScrollRectItem : SelectionToggle
    {
        [HideInInspector] public bool refreshed;
        protected IEnumerator enumerator;
        protected float switchTime = 0.2f;

        protected bool simpleMove = true;
        private RectTransform offset;

        #region Input Reaction
        protected override void Awake()
        {
            base.Awake();
            exclusiveToggle = true;
            canToggleOffSelf = false;
            toggleWhenSelected = true;
        }

        protected override void ToggleOn()
        {
            base.ToggleOn();
            AnimateOffset(48f, switchTime);
        }
        protected override void ToggleOff()
        {
            base.ToggleOff();
            AnimateOffset(0f, switchTime);
        }
        protected override void OnDisable()
        {
            KillOffsetTween();
            base.OnDisable();
        }
        #endregion

        #region Public Function

        public virtual void ToggleOnNow()
        {
            toggled = true;
            isOn = true;
            AnimateOffset(48f, 0f);
        }
        public virtual void ToggleOffNow()
        {
            toggled = false;
            isOn = false;
            AnimateOffset(0f, 0f);
        }

        public virtual void Dispose()
        {
            if (enumerator != null)
                StopCoroutine(enumerator);
            KillOffsetTween();
            Destroy(gameObject);
        }

        private void AnimateOffset(float x, float duration)
        {
            var target = GetOffset();
            if (target == null)
                return;
            target.DOKill();
            if (duration <= 0f)
            {
                var position = target.anchoredPosition;
                position.x = x;
                target.anchoredPosition = position;
                return;
            }
            target.DOAnchorPosX(x, duration)
                .SetEase(Ease.OutQuart)
                .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
        }

        private RectTransform GetOffset()
        {
            if (offset == null && Manager != null)
                offset = Manager.GetElement<RectTransform>("Offset");
            return offset;
        }

        private void KillOffsetTween()
        {
            if (offset != null)
                offset.DOKill();
        }
        public virtual void Refresh()
        {
            if (enumerator != null)
                StopCoroutine(enumerator);
            if (gameObject.activeInHierarchy)
            {
                enumerator = RefreshAsync();
                StartCoroutine(enumerator);
            }
        }
        protected virtual IEnumerator RefreshAsync()
        {
            refreshed = false;
            while (TextureManager.container == null)
                yield return null;

            var face = Manager.GetElement<RawImage>("Image");
            face.texture = TextureManager.container.black.texture;
            face.color = Color.white;

            enumerator = null;
            refreshed = true;
        }

        #endregion

        protected override void OnNavigation(AxisEventData eventData)
        {
            if (simpleMove)
            {
                if (eventData.moveDir == MoveDirection.Up)
                {
                    for (int i = 0; i < transform.parent.childCount; i++)
                    {
                        if (transform.parent.GetChild(i).GetComponent<SelectionToggle_ScrollRectItem>().index == index - 1)
                        {
                            UserInput.NextSelectionIsAxis = true;
                            EventSystem.current.SetSelectedGameObject(transform.parent.GetChild(i).gameObject);
                            break;
                        }
                    }
                }
                else if (eventData.moveDir == MoveDirection.Down)
                {
                    for (int i = 0; i < transform.parent.childCount; i++)
                    {
                        if (transform.parent.GetChild(i).GetComponent<SelectionToggle_ScrollRectItem>().index == index + 1)
                        {
                            UserInput.NextSelectionIsAxis = true;
                            EventSystem.current.SetSelectedGameObject(transform.parent.GetChild(i).gameObject);
                            break;
                        }
                    }
                }
            }
            else
                base.OnNavigation(eventData);
        }

    }
}
