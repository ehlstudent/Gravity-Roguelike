using System.Collections.Generic;
using GravityRoguelike.UI;
using GravityRoguelike.VFX;
using GravityRoguelike.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GravityRoguelike.Economy
{
    [DefaultExecutionOrder(-300)]
    public sealed class MerchantShopUI : MonoBehaviour
    {
        private static MerchantShopUI modal;
        private static int closedFrame = -1;
        public static bool BlocksInput => modal != null || closedFrame == Time.frameCount;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetModal() { modal = null; closedFrame = -1; }

        private ProceduralGameplayDemo demo;
        private RunEconomy run;
        private Canvas canvas;
        private RectTransform hud, panel;
        private TextMeshProUGUI amount, prompt, banner, purse, dialogue;
        private RectTransform list;
        private MerchantScrollRect scroll;
        private Button reroll;
        private AudioSource sound;
        private bool closing;
        private float originalScale, displayed, pulseUntil, redUntil, bannerUntil;
        private int target, shown = -1;
        private readonly Color gold = new Color(1,.83f,.44f), ink = new Color(.16f,.09f,.055f);
        private readonly List<Row> rows = new List<Row>();
        private sealed class Row
        {
            public ShopItemDefinition item;
            public Button button;
            public TextMeshProUGUI price, status;
            public Image paper;
        }
        public bool IsOpen => modal == this;
        bool InTradingRange => run?.PlayerBody != null && run.InMerchant && demo.CurrentStall != null &&
            Vector2.Distance(run.PlayerBody.position,demo.CurrentStall.transform.position)<=run.Pool.tradeRadius;
        public void Bind(ProceduralGameplayDemo generator,RunEconomy state)
        {
            demo=generator; run=state;
            if (canvas == null) Build();
            displayed=target=run.Gold; shown=-1;
            run.OnGoldChanged+=GoldChanged; run.InsufficientGold+=Refuse;
            run.OnItemPurchased+=Purchased; run.Ended+=Unbind;
            hud.gameObject.SetActive(true);
        }
        void Unbind()
        {
            if (run == null) return;
            CloseNow();
            run.OnGoldChanged-=GoldChanged; run.InsufficientGold-=Refuse;
            run.OnItemPurchased-=Purchased; run.Ended-=Unbind;
            run=null;
            hud.gameObject.SetActive(false); prompt.enabled=banner.enabled=false;
        }
        void OnDestroy() => Unbind();
        void GoldChanged(int value)
        {
            if (value>target) pulseUntil=Time.unscaledTime+.32f;
            target=value;
            if (IsOpen) RefreshRows();
        }
        void Refuse()
        {
            redUntil=Time.unscaledTime+.55f;
            if (IsOpen) dialogue.text=Line(run.Pool.refusals);
        }
        void Purchased(ShopItemDefinition item)
        {
            dialogue.text=Line(run.Pool.thanks)+"   "+item.description;
            demo.CurrentStall.Thank(); Play(run.Pool.buySound);
            GameVfx.EnsureInstance().ShowFloatingText(item.title,demo.PlayerPosition,gold);
            RefreshRows();
        }
        static string Line(string[] lines) => lines == null || lines.Length==0 ? "" : lines[Random.Range(0,lines.Length)];
        void Play(AudioClip clip) { if (clip!=null) sound.PlayOneShot(clip); }
        public void Arrive() { bannerUntil=Time.unscaledTime+2; Play(run.Pool.arrivalSound); }
        void Update()
        {
            if (run == null) return;
            bool playing=run.Player!=null && run.Player.isActiveAndEnabled && !run.PlayerHealth.IsDead;
            if (hud.gameObject.activeSelf!=playing) hud.gameObject.SetActive(playing);
            if (!playing) { prompt.enabled=banner.enabled=false; if (IsOpen) CloseNow(); return; }
            var keys=Keyboard.current;
            float now=Time.unscaledTime;
            displayed=Mathf.MoveTowards(displayed,target,Mathf.Max(18,Mathf.Abs(target-displayed)*10)*Time.unscaledDeltaTime);
            int balance=Mathf.RoundToInt(displayed);
            if (shown!=balance) { amount.SetText("{0}",balance); shown=balance; }
            amount.color=now<redUntil ? new Color(1,.32f,.22f) : gold;
            hud.localScale=Vector3.one*(1+Mathf.Max(0,pulseUntil-now)*.35f);
            banner.enabled=now<bannerUntil && !IsOpen;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (keys!=null && keys[run.Pool.debugGoldKey].wasPressedThisFrame) run.AddGold(run.Pool.debugGold);
#endif
            if (IsOpen)
            {
                if (keys!=null && (keys.escapeKey.wasPressedThisFrame || keys[run.Pool.interactKey].wasPressedThisFrame)) closing=true;
                if (closing && (keys==null || (!keys.escapeKey.isPressed && !keys[run.Pool.interactKey].isPressed)) &&
                    (Mouse.current==null || (!Mouse.current.leftButton.isPressed && !Mouse.current.rightButton.isPressed))) CloseNow();
                return;
            }
            bool near=InTradingRange && Time.timeScale>0 && !FrontEndMenu.BlocksGameplay;
            prompt.enabled=near;
            if (near && keys!=null && keys[run.Pool.interactKey].wasPressedThisFrame) Open();
        }
        public void Open()
        {
            if (!InTradingRange || modal!=null || Time.timeScale<=0 || FrontEndMenu.BlocksGameplay) return;
            originalScale=Time.timeScale; modal=this; closing=false; Time.timeScale=0;
            prompt.enabled=false; panel.gameObject.SetActive(true);
            dialogue.text=Line(run.Pool.greetings);
            RebuildRows();
        }
        void RebuildRows()
        {
            foreach (Transform child in list) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            rows.Clear();
            foreach (var item in run.Stock())
                if (item.AvailableTo(run.Choice)) MakeRow(item,rows.Count);
            list.sizeDelta=new Vector2(0,rows.Count*80);
            scroll.StopMovement();
            list.anchoredPosition=Vector2.zero;
            scroll.vertical=list.rect.height>scroll.viewport.rect.height;
            RefreshRows();
        }
        public void CloseNow()
        {
            if (!IsOpen) return;
            modal=null; closedFrame=Time.frameCount; closing=false;
            Time.timeScale=originalScale; panel.gameObject.SetActive(false);
        }
        void LateUpdate() { if (IsOpen) Time.timeScale=0; }
        void Build()
        {
            var obj=new GameObject("Run gold and merchant",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            obj.transform.SetParent(transform,false);
            canvas=obj.GetComponent<Canvas>(); canvas.renderMode=RenderMode.ScreenSpaceOverlay; canvas.sortingOrder=180;
            var scaler=obj.GetComponent<CanvasScaler>(); scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1280,720); scaler.matchWidthOrHeight=.5f;
            if (FindAnyObjectByType<EventSystem>()==null) new GameObject("Merchant UI input",typeof(EventSystem),typeof(InputSystemUIInputModule)).transform.SetParent(transform,false);
            sound=obj.AddComponent<AudioSource>(); sound.playOnAwake=false;
            hud=Box(obj.transform,"Gold",new Vector2(0,1),new Vector2(70,-57),new Vector2(114,29));
            Picture(hud,"Bronze",run.Pool.frame,new Vector2(0,0),hud.sizeDelta,Color.white);
            Picture(hud,"Coin",run.Pool.coin,new Vector2(-33,0),new Vector2(24,24),Color.white);
            amount=Label(hud,"0",new Vector2(12,0),new Vector2(76,28),20,gold);
            prompt=Label(obj.transform,"["+run.Pool.interactKey+"] Trade",new Vector2(0,-198),new Vector2(220,45),27,gold);
            banner=Label(obj.transform,"Merchant",new Vector2(0,170),new Vector2(340,60),37,gold);
            prompt.enabled=banner.enabled=false;
            panel=Box(obj.transform,"Lantern Exchange",Vector2.one*.5f,Vector2.zero,new Vector2(680,492));
            Picture(panel,"Bronze frame",run.Pool.frame,Vector2.zero,panel.sizeDelta,Color.white).raycastTarget=true;
            Picture(panel,"Stone",run.Pool.tablet,Vector2.zero,new Vector2(656,470),new Color(.75f,.63f,.51f));
            Picture(panel,"Portrait",run.Pool.portrait,new Vector2(-266,181),new Vector2(94,94),Color.white);
            Label(panel,"The Lantern Exchange",new Vector2(-30,192),new Vector2(410,40),31,gold);
            purse=Label(panel,"",new Vector2(225,193),new Vector2(114,36),23,gold);
            Picture(panel,"Purse",run.Pool.coin,new Vector2(177,193),new Vector2(25,25),Color.white);
            dialogue=Label(panel,"",new Vector2(25,150),new Vector2(532,46),17,Color.white);
            var view=Box(panel,"Wares",Vector2.one*.5f,new Vector2(0,-36),new Vector2(610,320));
            view.gameObject.AddComponent<Image>().color=new Color(.18f,.11f,.07f,.45f);
            view.gameObject.AddComponent<RectMask2D>();
            scroll=view.gameObject.AddComponent<MerchantScrollRect>(); scroll.horizontal=false; scroll.scrollSensitivity=8;
            scroll.movementType=ScrollRect.MovementType.Clamped; scroll.inertia=false;
            list=Box(view,"Stock",new Vector2(.5f,1),Vector2.zero,Vector2.zero);
            list.anchorMin=new Vector2(0,1); list.anchorMax=new Vector2(1,1); list.pivot=new Vector2(.5f,1);
            scroll.viewport=view; scroll.content=list;
            var rerollImage=Picture(panel,"Reroll stock",null,new Vector2(-210,-216),new Vector2(178,30),new Color(.37f,.23f,.13f));
            reroll=rerollImage.gameObject.AddComponent<Button>(); reroll.targetGraphic=rerollImage; rerollImage.raycastTarget=true;
            Label(reroll.transform,$"Reroll · {run.Pool.rerollPrice} gold",Vector2.zero,new Vector2(172,30),18,gold);
            reroll.onClick.AddListener(() =>
            {
                if (!IsOpen || closing || !run.TryReroll()) return;
                dialogue.text="Fresh wares.";
                RebuildRows();
            });
            var close=Picture(panel,"Close",null,new Vector2(252,-216),new Vector2(96,30),new Color(.37f,.23f,.13f));
            var btn=close.gameObject.AddComponent<Button>(); btn.targetGraphic=close; close.raycastTarget=true;
            btn.onClick.AddListener(()=>closing=true);
            Label(close.transform,"Close",Vector2.zero,new Vector2(92,30),18,gold);
            panel.gameObject.SetActive(false);
        }
        void MakeRow(ShopItemDefinition item,int index)
        {
            var rect=Box(list,item.title,new Vector2(.5f,1),new Vector2(0,-40-80*index),new Vector2(596,73));
            var paper=rect.gameObject.AddComponent<Image>(); paper.color=new Color(.85f,.73f,.52f);
            Picture(rect,"Icon",item.icon,new Vector2(-260,0),new Vector2(41,41),Color.white);
            var title=Label(rect,item.title,new Vector2(-62,14),new Vector2(334,33),22,ink);
            title.alignment=TextAlignmentOptions.Left;
            var details=Label(rect,item.description,new Vector2(-62,-14),new Vector2(334,33),15,ink);
            details.alignment=TextAlignmentOptions.Left;
            var button=rect.gameObject.AddComponent<Button>(); button.targetGraphic=paper;
            var palette=button.colors; palette.highlightedColor=new Color(1,.87f,.62f); button.colors=palette;
            var row=new Row { item=item,paper=paper,button=button };
            row.status=Label(rect,"",new Vector2(185,-12),new Vector2(208,28),15,ink);
            Picture(rect,"Coin",run.Pool.coin,new Vector2(150,14),new Vector2(20,20),Color.white);
            row.price=Label(rect,"",new Vector2(200,13),new Vector2(75,28),19,ink);
            button.onClick.AddListener(()=>{if (IsOpen && !closing) run.Buy(item);});
            rows.Add(row);
        }
        void RefreshRows()
        {
            purse.SetText("{0}",run.Gold);
            reroll.interactable=run.CanReroll();
            foreach (var row in rows)
            {
                var item=row.item;
                bool sold=run.Sold(item), useful=run.Useful(item), affordable=run.Gold>=run.Price(item);
                row.button.interactable=!sold && useful;
                row.paper.color=affordable && !sold ? new Color(.91f,.8f,.59f) : new Color(.67f,.59f,.48f);
                row.price.color=affordable ? ink : new Color(.58f,.05f,.04f);
                row.price.SetText("{0}",run.Price(item));
                row.status.text=(sold ? "Sold out" : !useful ? "Unavailable" : "Buy")+"  ·  "+run.Owned(item)+"/"+item.StackLimit;
            }
        }
        static RectTransform Box(Transform parent,string name,Vector2 anchor,Vector2 pos,Vector2 size)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false); rect.anchorMin=rect.anchorMax=anchor; rect.anchoredPosition=pos; rect.sizeDelta=size; return rect;
        }
        static Image Picture(Transform parent,string name,Sprite sprite,Vector2 pos,Vector2 size,Color color)
        {
            var image=Box(parent,name,Vector2.one*.5f,pos,size).gameObject.AddComponent<Image>();
            image.sprite=sprite; image.color=color; image.raycastTarget=false; return image;
        }
        static TextMeshProUGUI Label(Transform parent,string text,Vector2 pos,Vector2 size,float font,Color color)
        {
            var label=Box(parent,"Label",Vector2.one*.5f,pos,size).gameObject.AddComponent<TextMeshProUGUI>();
            label.text=text; label.fontSize=font; label.color=color; label.alignment=TextAlignmentOptions.Center;
            label.raycastTarget=false; return label;
        }
    }
}
