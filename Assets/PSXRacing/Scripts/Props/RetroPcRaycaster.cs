using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSXRacing.Props
{
    // Keep the project's EventSystem, navigation graph, scroll wheel and Button callbacks.
    public sealed class RetroPcRaycaster : BaseRaycaster
    {
        public RetroPcDisplay display;
        public GraphicRaycaster source;
        public override Camera eventCamera => display ? display.Viewer : null;
        public override void Raycast(PointerEventData e, List<RaycastResult> hits)
        {
            if (!display || !display.IsDisplaying || !display.Target || !eventCamera || !source || !source.gameObject.activeInHierarchy) return;
            var p = e.position;
            if (!eventCamera.pixelRect.Contains(p) || !display.TryUV(eventCamera.ScreenPointToRay(p),out var uv)) return;
            try
            {
                e.position = new Vector2(uv.x * display.Target.width, uv.y * display.Target.height);
                source.Raycast(e, hits);
            }
            finally { e.position = p; }
        }
    }
}
