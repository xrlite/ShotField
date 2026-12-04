#if UNITY_EDITOR
using UnityEngine;

namespace ShotField.EditorTools
{
    public static partial class FiveMaoSetBuilder
    {
        private static void BuildHandProps(Transform room,Material zinc,Material charcoal,Material top)
        {
            var paper=Surface("CupPaper","D7CAB0",.35f);
            var cup=Group("HotWaterCup",room); cup.localPosition=new(2.26f,1.0f,.33f);
            Shape("Cup shell",PrimitiveType.Cylinder,new(0,.065f,0),new(.091f,.064f,.091f),paper,cup);
            Shape("Lid rim",PrimitiveType.Cylinder,new(0,.126f,0),new(.097f,.012f,.097f),top,cup);
            var cable=Surface("OldWhiteCable","D0C5AE",.34f);
            var plug=Group("ChargeCable",room);
            Vector3[] bends={new(2.51f,.35f,.22f),new(2.66f,.58f,.24f),new(2.63f,.96f,.25f),new(2.64f,1.025f,.39f),new(2.51f,1.025f,.47f)};
            for(int i=0;i<bends.Length-1;i++) Bar("Cable segment",bends[i],bends[i+1],.012f,cable,plug);
            Bar("Cable repair tape",new(2.646f,.70f,.243f),new(2.642f,.79f,.246f),.020f,charcoal,plug);
            Box("USB connector",new(2.52f,1.023f,.47f),new(.031f,.019f,.028f),cable,plug);
            var phone=Group("CrackedPhone",room); phone.localPosition=Phone;
            Box("Phone graphite rim",Vector3.zero,new(.148f,.020f,.276f),charcoal,phone);
            Box("Phone glass",new(0,.012f,0),new(.134f,.007f,.261f),Surface("PhoneGlass","203638",.85f,.1f),phone);
            var red=Surface("BatteryRed","B33F3C",.38f,0,.55f);
            var green=Surface("BatteryGreen","388A63",.32f,0,.75f);
            CreateBatteryCard(phone,"Battery_1",red,"1%");
            CreateBatteryCard(phone,"Battery_2",green,"2%").gameObject.SetActive(false);
            var crack=Surface("PhoneCrack","93AAA8",.54f,0,.21f);
            Vector3[][] rays={
                new[]{new Vector3(-.037f,.019f,-.057f),new Vector3(-.06f,.019f,-.11f)},
                new[]{new Vector3(-.037f,.019f,-.057f),new Vector3(.006f,.019f,-.028f),new Vector3(.06f,.019f,-.039f)},
                new[]{new Vector3(-.037f,.019f,-.057f),new Vector3(-.024f,.019f,-.009f),new Vector3(-.048f,.019f,.048f)},
                new[]{new Vector3(-.037f,.019f,-.057f),new Vector3(.017f,.019f,-.083f),new Vector3(.052f,.019f,-.062f)}
            };
            foreach(var ray in rays) for(int i=0;i<ray.Length-1;i++) Bar("Hairline fracture",ray[i],ray[i+1],.0018f,crack,phone);
            var cat=Group("ManekiNeko",room); cat.localPosition=new(2.33f,1.01f,.51f);
            var gold=Surface("CatPlastic","C39850",.67f,.21f);
            Box("Cat plinth",new(0,.021f,0),new(.16f,.038f,.127f),charcoal,cat);
            Shape("Cat body",PrimitiveType.Sphere,new(0,.082f,0),new(.102f,.125f,.094f),gold,cat);
            Shape("Cat head",PrimitiveType.Sphere,new(0,.168f,0),new(.107f,.081f,.092f),gold,cat);
            for(int i=-1;i<=1;i+=2)
            {
                var ear=Box("Cat ear",new(i*.036f,.203f,0),new(.033f,.057f,.035f),gold,cat);
                ear.localRotation=Quaternion.Euler(0,0,i*25f);
                Shape("Eye",PrimitiveType.Sphere,new(i*.022f,.173f,.043f),new(.013f,.012f,.009f),charcoal,cat);
            }
            Box("Cat collar",new(0,.130f,.01f),new(.083f,.018f,.077f),red,cat);
            var paw=Group("CatRaisedArm",cat); paw.localPosition=new(.053f,.092f,.019f);
            Shape("Raised paw",PrimitiveType.Sphere,new(0,.054f,0),new(.032f,.104f,.037f),gold,paw);
            var coins=Group("TwoDimes",room); coins.localPosition=new(2.32f,1.005f,.625f);
            for(int i=0;i<2;i++) Shape("Dime "+(i+1),PrimitiveType.Cylinder,new(i*.031f,.003f,i*-.009f),new(.021f,.002f,.021f),zinc,coins);
            var towel=Group("StripedTowel");
            var knit=Surface("TowelIvory","B9B7AB"); var stripe=Surface("TowelGreyBlue","667D8A");
            Box("Towel cloth",Vector3.zero,new(.39f,.017f,.24f),knit,towel);
            for(int i=-2;i<=2;i++) Box("Woven stripe",new(0,.010f,i*.044f),new(.38f,.004f,.012f),stripe,towel);
            var umbrella=Group("CrookedUmbrella");
            Shape("Umbrella canopy",PrimitiveType.Sphere,Vector3.zero,new(1.20f,.37f,.99f),charcoal,umbrella);
            Bar("Umbrella shaft",new(0,-.72f,0),new(.08f,.09f,0),.032f,zinc,umbrella);
            Box("Umbrella crooked tip",new(.12f,.20f,0),new(.11f,.05f,.05f),zinc,umbrella).localRotation=Quaternion.Euler(0,0,31f);
            var bag=Group("RainFoodBag");
            Shape("Bag body",PrimitiveType.Sphere,new(0,-.09f,0),new(.31f,.38f,.27f),charcoal,bag);
            Bar("Bag handle",new(-.05f,.08f,0),new(.04f,.156f,0),.033f,charcoal,bag);
        }

        private static Transform CreateBatteryCard(Transform phone,string name,Material bg,string value)
        {
            var screen=Group(name,phone);
            Box("Screen glow",new(0,.015f,0),new(.117f,.012f,.231f),bg,screen);
            Label("Battery readout",value,new(0,.023f,.012f),Vector3.forward,.033f,Color.white,screen);
            screen.Find("Battery readout").localRotation=Quaternion.Euler(90,0,0);
            return screen;
        }
    }
}
#endif
