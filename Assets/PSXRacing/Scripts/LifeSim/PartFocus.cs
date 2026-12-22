using UnityEngine;
using UnityEngine.EventSystems;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// A control's own "you are here", for the parts shop and the tuning page:
    /// a ring drawn round it while the pad, the keys or the pointer is on it
    /// (the menu's colour tint cannot be seen on an amber tile), and what the
    /// page does when the cursor arrives (another picture, another help line).
    /// </summary>
    public class PartFocus : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public GameObject ring;
        public System.Action onFocus;
        bool selected, hovered;

        public void OnSelect(BaseEventData e) { selected = true; Show(); onFocus?.Invoke(); }
        public void OnDeselect(BaseEventData e) { selected = false; Show(); }
        public void OnPointerEnter(PointerEventData e) { hovered = true; Show(); onFocus?.Invoke(); }
        public void OnPointerExit(PointerEventData e) { hovered = false; Show(); }

        void Show() { if (ring != null) ring.SetActive(selected || hovered); }
        void OnDisable() { selected = hovered = false; if (ring != null) ring.SetActive(false); }
    }
}
