using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;


namespace StarterAssets
{
    public class TouchscreenInput : MonoBehaviour
    {
        [Header("Settings")]
        [Tooltip("Move joystick magnitude is in [-1;1] range, this multiply it before sending it to move event")]
        public float MoveMagnitudeMultiplier = 1.0f;
        [Tooltip("Look joystick magnitude is in [-1;1] range, this multiply it before sending it to move event")]
        public float LookMagnitudeMultiplier = 1.0f;
        public bool InvertLookY;

        [Header("Events")]
        public UnityEvent<Vector2> MoveEvent;
        public UnityEvent<Vector2> LookEvent;
        public UnityEvent<bool> JumpEvent;
        public UnityEvent<bool> SprintEvent;
        public UnityEvent<bool> CrouchEvent;

        private UIDocument m_Document;

        private VirtualJoystick m_MoveJoystick;
        private VirtualJoystick m_LookJoystick;
        private readonly List<Action> holdButtonResetters = new List<Action>();

        private void Awake()
        {
            m_Document = GetComponent<UIDocument>();
            // Match the menu's default: inversion is off until the player explicitly enables it.
            InvertLookY = PlayerPrefs.GetInt("kavs.invertY", 0) != 0;

            var safeArea = Screen.safeArea;

            var root = m_Document.rootVisualElement;

            root.style.position = Position.Absolute;
            root.style.left = safeArea.xMin;
            root.style.right = Screen.width - safeArea.xMax;
            root.style.top = Screen.height - safeArea.yMax;
            root.style.bottom = safeArea.yMin;
        }

        private void Start()
        {
            var joystickMove = m_Document.rootVisualElement.Q<VisualElement>("JoystickMove");
            var joystickLook = m_Document.rootVisualElement.Q<VisualElement>("JoystickLook");

            m_MoveJoystick = new VirtualJoystick(joystickMove);
            m_MoveJoystick.JoystickEvent.AddListener(mov =>
            {
                MoveEvent.Invoke(mov * MoveMagnitudeMultiplier);
            }); ;

            m_LookJoystick = new VirtualJoystick(joystickLook);
            m_LookJoystick.JoystickEvent.AddListener(mov =>
            {
                if (InvertLookY)
                    mov.y *= -1;

                LookEvent.Invoke(mov * LookMagnitudeMultiplier);
            });

            BindHoldButton("ButtonJump", JumpEvent);
            BindHoldButton("ButtonSprint", SprintEvent);
            BindHoldButton("ButtonCrouch", CrouchEvent);
        }

        private void BindHoldButton(string elementName, UnityEvent<bool> output)
        {
            VisualElement button = m_Document.rootVisualElement.Q<VisualElement>(elementName);
            if (button == null)
            {
                Debug.LogError("[KAVS Mobile Input] UI element was not found: " + elementName, this);
                return;
            }

            // One finger owns a hold button until its pointer is released or cancelled.
            // This prevents hover transitions and interrupted touches from leaving actions stuck.
            int activePointerId = -1;

            void Release(int pointerId)
            {
                if (activePointerId != pointerId)
                    return;

                if (button.HasPointerCapture(pointerId))
                    button.ReleasePointer(pointerId);

                activePointerId = -1;
                output?.Invoke(false);
            }

            button.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (activePointerId >= 0)
                    return;

                activePointerId = evt.pointerId;
                button.CapturePointer(activePointerId);
                output?.Invoke(true);
            });
            button.RegisterCallback<PointerUpEvent>(evt => Release(evt.pointerId));
            button.RegisterCallback<PointerCancelEvent>(evt => Release(evt.pointerId));

            holdButtonResetters.Add(() =>
            {
                if (activePointerId >= 0)
                    Release(activePointerId);
            });
        }

        private void OnDisable()
        {
            for (int i = 0; i < holdButtonResetters.Count; i++)
                holdButtonResetters[i]?.Invoke();

            m_MoveJoystick?.Reset();
            m_LookJoystick?.Reset();
        }
    }
    public class VirtualJoystick
    {
        public VisualElement BaseElement;
        public VisualElement Thumbstick;

        public UnityEvent<Vector2> JoystickEvent = new();

        public VirtualJoystick(VisualElement root)
        {
            BaseElement = root;
            Thumbstick = root.Q<VisualElement>("JoystickHandle");

            BaseElement.RegisterCallback<PointerDownEvent>(HandlePress);
            BaseElement.RegisterCallback<PointerMoveEvent>(HandleDrag);
            BaseElement.RegisterCallback<PointerUpEvent>(HandleRelease);
            BaseElement.RegisterCallback<PointerCancelEvent>(HandleCancel);
        }

        private int activePointerId = -1;

        void HandlePress(PointerDownEvent evt)
        {
            if (activePointerId >= 0)
                return;

            activePointerId = evt.pointerId;
            BaseElement.CapturePointer(evt.pointerId);
        }

        void HandleRelease(PointerUpEvent evt)
        {
            EndPointer(evt.pointerId);
        }

        void HandleCancel(PointerCancelEvent evt)
        {
            EndPointer(evt.pointerId);
        }

        void EndPointer(int pointerId)
        {
            if (activePointerId != pointerId)
                return;

            if (BaseElement.HasPointerCapture(pointerId))
                BaseElement.ReleasePointer(pointerId);

            activePointerId = -1;
            Thumbstick.style.left = Length.Percent(50);
            Thumbstick.style.top = Length.Percent(50);
            JoystickEvent.Invoke(Vector2.zero);
        }

        public void Reset()
        {
            if (activePointerId >= 0)
                EndPointer(activePointerId);
            else
                JoystickEvent.Invoke(Vector2.zero);
        }

        void HandleDrag(PointerMoveEvent evt)
        {
            if (activePointerId != evt.pointerId || !BaseElement.HasPointerCapture(evt.pointerId)) return;

            var width = BaseElement.contentRect.width;
            var center = new Vector3(width / 2, width / 2);
            var centerToPosition = evt.localPosition - center;

            if (centerToPosition.magnitude > width / 2)
            {
                centerToPosition = centerToPosition.normalized * width / 2;
            }

            var newPos = center + centerToPosition;

            Thumbstick.style.left = newPos.x;
            Thumbstick.style.top = newPos.y;

            centerToPosition /= (width / 2);
            //we invert y as the y of UI goes down, but pushing the joystick up is expected to give a positive y value
            centerToPosition.y *= -1;

            JoystickEvent.Invoke(centerToPosition);
        }
    }
}