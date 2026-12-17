using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Events;

namespace PSXRacing.Props
{
    // Local translations are in metres. The desk is the root's XZ plane.
    [DefaultExecutionOrder(-20)]
    public sealed class RetroPcControls : MonoBehaviour
    {
        public RetroPcDisplay display;
        public Transform keyboard, mouse, rocker, monitorKey, left, right, wheel;
        public Transform[] keys;
        public BoxCollider[] caps;
        public Collider keyboardBody, mouseBody, leftHit, rightHit, wheelHit, rockerHit, monitorHit;
        public Renderer powerLight, diskLight, monitorLight;
        [Tooltip("Only listen when the connected computer has input focus.")]
        public bool acceptInput = true;
        public UnityEvent<string> textInput = new UnityEvent<string>();
        public UnityEvent<string> keyPressed = new UnityEvent<string>();
        public UnityEvent onSubmit = new UnityEvent(), onBackspace = new UnityEvent();
        public UnityEvent<bool> powerChanged = new UnityEvent<bool>();
        public UnityEvent<int> mouseClicked = new UnityEvent<int>();
        public UnityEvent<float> wheelScrolled = new UnityEvent<float>();
        public UnityEvent<Vector2> cursorMoved = new UnityEvent<Vector2>();
        public bool Power { get; private set; }
        public bool Monitor { get; private set; }
        public bool Online => Power && Monitor && display && display.IsDisplaying;
        public Vector2 CursorUV {get; private set;} = new Vector2(.5f,.5f);
        public float WheelAngle {get; private set;}
        public bool Dragging => dragged;
        public static readonly Vector3 KeyboardHome = new Vector3(.003f,0,-.158f);
        public static readonly Vector3 MouseHome = new Vector3(.341f,0,-.159f);

        static readonly string[] Labels = {
            "~","1","2","3","4","5","6","7","8","9","0","-","=","BACK",
            "TAB","Q","W","E","R","T","Y","U","I","O","P","[","]","\\",
            "CAPS","A","S","D","F","G","H","J","K","L",";","'","ENTER",
            "SHIFT","Z","X","C","V","B","N","M",",",".","/","SHIFT",
            "CTRL","SYS","ALT"," ","ALT","FN","MENU","CTRL"};
        static readonly Key[] Hardware = {
            Key.Backquote,Key.Digit1,Key.Digit2,Key.Digit3,Key.Digit4,Key.Digit5,Key.Digit6,Key.Digit7,Key.Digit8,Key.Digit9,Key.Digit0,Key.Minus,Key.Equals,Key.Backspace,
            Key.Tab,Key.Q,Key.W,Key.E,Key.R,Key.T,Key.Y,Key.U,Key.I,Key.O,Key.P,Key.LeftBracket,Key.RightBracket,Key.Backslash,
            Key.CapsLock,Key.A,Key.S,Key.D,Key.F,Key.G,Key.H,Key.J,Key.K,Key.L,Key.Semicolon,Key.Quote,Key.Enter,
            Key.LeftShift,Key.Z,Key.X,Key.C,Key.V,Key.B,Key.N,Key.M,Key.Comma,Key.Period,Key.Slash,Key.RightShift,
            Key.LeftCtrl,Key.LeftMeta,Key.LeftAlt,Key.Space,Key.RightAlt,Key.None,Key.ContextMenu,Key.RightCtrl};
        bool shift,capsLock,dragged;
        readonly float[] pulse = new float[61];
        readonly Vector3[] rest = new Vector3[61];
        Quaternion leftRest,rightRest,wheelRest;
        Vector3 monitorRest;
        float diskUntil,monitorUntil,clickL,clickR,clickM;
        int grabbed=-1, heldKey=-1, button=-1;
        Vector2 downPoint, pointerStart;
        Vector3 downOnPlane, origin;
        Keyboard source;
        MaterialPropertyBlock lamps;
        bool ledOn,ledDisk,ledMonitor;
        readonly List<RaycastResult> hits=new List<RaycastResult>();
        void Awake()
        {
            lamps=new MaterialPropertyBlock();
            for(int i=0;i<keys.Length;i++)rest[i]=keys[i].localPosition;
            leftRest=left.localRotation;rightRest=right.localRotation;wheelRest=wheel.localRotation;
            monitorRest=monitorKey.localPosition;
        }
        void Listen(Keyboard k)
        {
            if(source==k)return;
            if(source!=null)source.onTextInput-=OnCharacter;
            source=k;
            if(source!=null)source.onTextInput+=OnCharacter;
        }
        void OnDisable(){Listen(null);CancelGrip();}
        void OnCharacter(char c)
        {
            if(acceptInput && Online && !char.IsControl(c) && !source.ctrlKey.isPressed && !source.altKey.isPressed)
            { textInput.Invoke(c.ToString()); Activity(); }
        }
        public void Activity() => diskUntil=Time.unscaledTime+.14f;
        public void Session(bool state)
        {
            Power=Monitor=state;shift=capsLock=false;CancelGrip();
            if(state)Activity();
        }
        public void SetPower(bool on)
        {
            if(on==Power)return;
            Power=on;Monitor=on;shift=capsLock=false;
            display.Show(on?display.Target:null);
            if(on)Activity();
            powerChanged.Invoke(on);
        }
        public void ToggleMonitor()
        {
            monitorUntil=Time.unscaledTime+.12f;
            if(!Power)return;
            Monitor=!Monitor;display.Show(Monitor?display.Target:null);
        }
        public void MoveKeyboard(Vector3 local)
        {
            keyboard.localPosition=new Vector3(Mathf.Clamp(local.x,-.087f,.015f),0,Mathf.Clamp(local.z,-.253f,-.153f));
        }
        public void MoveMouse(Vector3 local)
        {
            mouse.localPosition=new Vector3(Mathf.Clamp(local.x,.326f,.436f),0,Mathf.Clamp(local.z,-.254f,-.134f));
        }
        public void ResetLayout(){MoveKeyboard(KeyboardHome);MoveMouse(MouseHome);}
        // Clickable 3D keys, with latched Shift for single-pointer operation.
        public void TapKey(int i)
        {
            if(i<0||i>=keys.Length)return;
            pulse[i]=Time.unscaledTime+.105f;
            if(!Online)return;
            Activity();
            string label=Labels[i];
            keyPressed.Invoke(label);
            if(label=="SHIFT"){shift=!shift;return;}
            if(label=="CAPS"){capsLock=!capsLock;return;}
            if(label=="ENTER")onSubmit.Invoke();
            else if(label=="BACK")onBackspace.Invoke();
            else if(label.Length==1)
            {
                char ch=label[0];
                bool upper=shift || (source!=null && source.shiftKey.isPressed);
                if(char.IsLetter(ch))ch=(upper^capsLock)?ch:char.ToLowerInvariant(ch);
                else
                {
                    const string normal="~1234567890-=[]\\;',./";
                    const string shifted="~!@#$%^&*()_+{}|:\"<>?";
                    int k=normal.IndexOf(ch);
                    if(upper && k>=0)ch=shifted[k];
                }
                textInput.Invoke(ch.ToString());
            }
            shift=false;
        }
        public void Aim(Vector2 uv)
        {
            CursorUV=new Vector2(Mathf.Clamp01(uv.x),Mathf.Clamp01(uv.y));
            cursorMoved.Invoke(CursorUV);
        }
        public void Click(int index)
        {
            if(index==0)clickL=Time.unscaledTime+.12f;
            else if(index==1)clickR=Time.unscaledTime+.12f;
            else clickM=Time.unscaledTime+.12f;
            if(!Online)return;
            Activity();mouseClicked.Invoke(index);
            Dispatch(index,0);
        }
        public void Scroll(float ticks,bool sendToCanvas=true)
        {
            WheelAngle=Mathf.Repeat(WheelAngle+ticks*24f,360);
            if(!Online)return;
            wheelScrolled.Invoke(ticks);
            if(sendToCanvas)Dispatch(0,ticks);
        }
        void Dispatch(int index,float ticks)
        {
            if(!EventSystem.current||!display.Target||!display.MenuRaycaster)return;
            var ev=new PointerEventData(EventSystem.current);
            ev.position=CursorUV*new Vector2(display.Target.width,display.Target.height);
            ev.button=(PointerEventData.InputButton)index;
            hits.Clear();display.MenuRaycaster.Raycast(ev,hits);
            if(hits.Count==0)return;
            ev.pointerCurrentRaycast=hits[0];
            var obj=hits[0].gameObject;
            if(ticks!=0){
                ev.scrollDelta=Vector2.up*ticks*6;
                ExecuteEvents.ExecuteHierarchy(obj,ev,ExecuteEvents.scrollHandler);return;
            }
            ev.pointerPressRaycast=hits[0];ev.pressPosition=ev.position;
            var press=ExecuteEvents.ExecuteHierarchy(obj,ev,ExecuteEvents.pointerDownHandler);
            if(press)ExecuteEvents.Execute(press,ev,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.ExecuteHierarchy(obj,ev,ExecuteEvents.pointerClickHandler);
        }
        void CancelGrip(){grabbed=heldKey=button=-1;dragged=false;}
        Vector3 OnTable(Ray ray)
        {
            var plane=new Plane(transform.up,transform.position);
            return plane.Raycast(ray,out var t)?transform.InverseTransformPoint(ray.GetPoint(t)):downOnPlane;
        }
        void Grip(Ray ray,Vector2 pixel)
        {
            CancelGrip();
            if(rockerHit.Raycast(ray,out _,5)){SetPower(!Power);return;}
            if(monitorHit.Raycast(ray,out _,5)){ToggleMonitor();return;}
            downPoint=pixel;downOnPlane=OnTable(ray);
            float best=5f;
            for(int i=0;i<caps.Length;i++)
                if(caps[i].Raycast(ray,out var hit,best)){heldKey=i;best=hit.distance;}
            if(heldKey>=0 || keyboardBody.Raycast(ray,out _,5))
            {grabbed=0;origin=keyboard.localPosition;return;}
            if(wheelHit.Raycast(ray,out _,5))button=2;
            else if(leftHit.Raycast(ray,out _,5))button=0;
            else if(rightHit.Raycast(ray,out _,5))button=1;
            if(button>=0 || mouseBody.Raycast(ray,out _,5))
            {grabbed=1;origin=mouse.localPosition;pointerStart=CursorUV;}
        }
        void Update()
        {
            bool active=acceptInput && display && display.Viewer;
            Listen(active ? Keyboard.current : null);
            if(!active){CancelGrip();return;}
            if(source!=null && Online)
            {
                for(int i=0;i<Hardware.Length;i++)
                {
                    if(Hardware[i]==Key.None || !source[Hardware[i]].wasPressedThisFrame)continue;
                    pulse[i]=Time.unscaledTime+.09f;
                    keyPressed.Invoke(Labels[i]);Activity();
                    if(i==13)onBackspace.Invoke();
                    if(i==40)onSubmit.Invoke();
                }
                if(source.numpadEnterKey.wasPressedThisFrame)onSubmit.Invoke();
            }
            var ptr=Mouse.current;
            if(ptr==null)return;
            var pixel=ptr.position.ReadValue();
            var ray=display.Viewer.ScreenPointToRay(pixel);
            bool over=display.TryUV(ray,out Vector2 uv) && Online;
            if(ptr.leftButton.wasPressedThisFrame && display.Viewer.pixelRect.Contains(pixel))Grip(ray,pixel);
            if(grabbed>=0 && (ptr.leftButton.isPressed || ptr.leftButton.wasReleasedThisFrame))
            {
                if((pixel-downPoint).sqrMagnitude>16)dragged=true;
                if(dragged)
                {
                    var next=origin+OnTable(ray)-downOnPlane;
                    if(grabbed==0)MoveKeyboard(next);
                    else
                    {
                        MoveMouse(next);
                        // Continue tracking at the desk stops so every corner is reachable.
                        var delta=next-origin;
                        if(Online)Aim(pointerStart+new Vector2(delta.x*10,delta.z*12));
                    }
                }
                if(ptr.leftButton.wasReleasedThisFrame){
                    if(!dragged){if(heldKey>=0)TapKey(heldKey);else if(button>=0)Click(button);}
                    CancelGrip();
                }
            }
            else if(grabbed>=0)CancelGrip();
            else if(over)
            {
                if(ptr.scroll.ReadValue().y!=0 || ptr.leftButton.wasPressedThisFrame || ptr.rightButton.wasPressedThisFrame)Aim(uv);
                if(ptr.leftButton.wasPressedThisFrame){clickL=Time.unscaledTime+.12f;mouseClicked.Invoke(0);Activity();}
                if(ptr.rightButton.wasPressedThisFrame){clickR=Time.unscaledTime+.12f;mouseClicked.Invoke(1);}
                if(ptr.middleButton.wasPressedThisFrame){clickM=Time.unscaledTime+.12f;mouseClicked.Invoke(2);}
            }
            if(!over && ptr.rightButton.wasPressedThisFrame && mouseBody.Raycast(ray,out _,5))Click(1);
            float y=ptr.scroll.ReadValue().y;
            if(y!=0 && (over||mouseBody.Raycast(ray,out _,5)||wheelHit.Raycast(ray,out _,5)))
                Scroll(Mathf.Abs(y)>=100?y/120f:y,!over);
        }
        void Lamp(Renderer light, bool on, ref bool state,Color color)
        {
            if(on==state)return;
            state=on;lamps.Clear();
            if(on)lamps.SetColor("_EmissionColor",color);
            light.SetPropertyBlock(lamps);
        }
        void LateUpdate()
        {
            var now=Time.unscaledTime;float step=Time.unscaledDeltaTime;
            for(int i=0;i<keys.Length;i++){
                bool down=(heldKey==i&&!dragged) || pulse[i]>now || (source!=null&&Hardware[i]!=Key.None&&source[Hardware[i]].isPressed);
                Vector3 target=rest[i]+(down?Vector3.down*.0032f:Vector3.zero);
                if(keys[i].localPosition!=target)keys[i].localPosition=Vector3.MoveTowards(keys[i].localPosition,target,step*.12f);
            }
            rocker.localRotation=Quaternion.RotateTowards(rocker.localRotation,Quaternion.Euler(0,Power?14:0,0),step*230);
            monitorKey.localPosition=monitorRest+(monitorUntil>now?new Vector3(0,-.0005f,.0024f):Vector3.zero);
            left.localRotation=Quaternion.RotateTowards(left.localRotation,leftRest*Quaternion.Euler(clickL>now||(!dragged&&button==0)?2.15f:0,0,0),step*80);
            right.localRotation=Quaternion.RotateTowards(right.localRotation,rightRest*Quaternion.Euler(clickR>now||(!dragged&&button==1)?2.15f:0,0,0),step*80);
            wheel.localRotation=wheelRest*Quaternion.Euler(WheelAngle,0,0);
            wheel.localPosition=new Vector3(-.014297f,clickM>now||(!dragged&&button==2)?.0385f:.04f,.02523f);
            Lamp(powerLight,Power,ref ledOn,new Color(.06f,.92f,.32f));
            Lamp(monitorLight,Online,ref ledMonitor,new Color(.05f,.81f,.19f));
            Lamp(diskLight,Power&&diskUntil>now,ref ledDisk,new Color(1.5f,.37f,.012f));
        }
    }
}
