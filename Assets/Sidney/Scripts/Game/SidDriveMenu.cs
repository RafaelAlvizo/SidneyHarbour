using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    internal static class SidDriveMenu
    {
        static int lastClose = -10;
        internal static bool ConsumesClick => SidWindows.HasOpen || Time.frameCount <= lastClose + 1;

        internal static void Open(SidVehicle car)
        {
            if (!car || SidVehicle.Driving != car) return;
            var body = SidUI.Modal("Where to?", out var root, 690, 384, null, SidWindows.CloseTop);
            SidWindows.Push(root, () => lastClose = Time.frameCount);
            var list = SidUI.VStack(body, 12, 0, TextAnchor.MiddleCenter);
            list.Fill();
            Choice(list, "Drive around", "icon_car", SidUI.Style.Primary, SidWindows.CloseTop);
            Choice(list, "Choose a destination", "icon_pin", SidUI.Style.Secondary, () =>
            {
                SidWindows.CloseTop();
                Destinations(car);
            });
        }

        static void Choice(Transform parent,string title,string icon,SidUI.Style style,Action choose)
        {
            var button = SidUI.Button(parent,title,choose,style,27,0,78);
            var art=Resources.Load<Sprite>("UI/"+icon);
            if (!art) return;
            var badge=SidUI.Panel(button.transform, style==SidUI.Style.Primary ? SidUI.Cream : SidUI.PaperDark, SidUI.Circle,"Icon well");
            badge.raycastTarget=false;
            ((RectTransform)badge.transform).At(new Vector2(0,.5f),new Vector2(41,0),new Vector2(49,49)).pivot=new Vector2(.5f,.5f);
            var image=SidUI.Icon(badge.transform,art,SidUI.Ink,31);image.raycastTarget=false;
            ((RectTransform)image.transform).At(new Vector2(.5f,.5f),Vector2.zero,new Vector2(31,31));
        }

        internal static IEnumerable<(string label,Vector3 position)> Places()
        {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var home=SidHousing.I ? SidHousing.I.HouseOutside : null;
            if (home) { names.Add("My home"); yield return ("My home",home.position); }
            foreach(var place in SidCozyData.Places)
                if (names.Add(place.label)) yield return (place.label,place.stand);
            foreach(var store in SidStore.All.Where(s=>s && (s.kind==SidStore.Kind.Shop || s.kind==SidStore.Kind.Residence) && s.outside)
                    .OrderBy(s=>s.label,StringComparer.OrdinalIgnoreCase))
                if (!string.IsNullOrWhiteSpace(store.label) && store.DoorPosition.y>-3 && names.Add(store.label))
                    yield return (store.label,store.DoorPosition);
        }

        internal static void Destinations(SidVehicle car)
        {
            if (!car || SidVehicle.Driving!=car) return;
            var body=SidUI.Modal("Pick a destination",out var root,730,665,"Your car will park near the entrance.",SidWindows.CloseTop);
            SidWindows.Push(root,()=>lastClose=Time.frameCount);
            var scroll=SidUI.Scroll(body,out var content);scroll.Fill();
            var stack=content.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.spacing=10;stack.padding=new RectOffset(2,10,4,12);
            stack.childControlWidth=true;stack.childForceExpandWidth=true;
            stack.childControlHeight=true;stack.childForceExpandHeight=false;
            SidUI.Fit(content);
            foreach(var place in Places())
            {
                var stop=place;
                var b=SidUI.Button(content,stop.label,() =>
                {
                    SidWindows.CloseTop();
                    if (SidVehicle.Driving==car && SidCarCall.DriveTo(car,stop.position))
                        SidHUD.I?.Toast("Driving to "+stop.label,SidUI.Sea,2.5f);
                },SidUI.Style.Secondary,23,0,60);
                var label=b.GetComponentInChildren<Text>();
                if (label) { label.alignment=TextAnchor.MiddleLeft; label.rectTransform.offsetMin+=Vector2.right*24; }
            }
        }
    }
}
