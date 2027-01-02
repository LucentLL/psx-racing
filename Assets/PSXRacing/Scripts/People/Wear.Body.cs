using UnityEngine;

namespace PSXRacing.People
{
    // THE BODY OF A MADE PERSON (owner, 2027-01-02: "new character creation options (and updated models)"): the shape of the owner's Driver Studio, Creator_v22.
    // Shape, bodyPoint and handPoint are its own code word for word (Unity/Paddock/ModularDriver.cs), so that a look has the same body here and there;
    // pk22/code.py takes them over anew when a later version comes. All dials at zero and figure 0: the bodies of PC153.
    public static partial class Wear
    {
        /// <summary>The 37 dials of a body by number, -100 to 100 (two of them from 0).</summary>
        public const int Dials = 37;
        public partial class Look
        {
            public int muscle, bodyFat, skeleton, contour, headSize, neckLength, neckWidth, shoulders, slope, chest, chestDepth, bust, bustShape, armLength, biceps, forearms, wrists, torso, waist, stomach, hips, seatSize, projection, thighs, calves, legLength, inseam, legRatio, handSize, palmWidth, fingers, footLength, footWidth, ankles, shoulderRoll, slouch, stance;
            public int figure, bustSupport; public string hands = "", band = "";
            public int Dial(int k) { switch (k) { case 0: return muscle; case 1: return bodyFat; case 2: return skeleton; case 3: return contour; case 4: return headSize; case 5: return neckLength; case 6: return neckWidth; case 7: return shoulders; case 8: return slope; case 9: return chest; case 10: return chestDepth; case 11: return bust; case 12: return bustShape; case 13: return armLength; case 14: return biceps; case 15: return forearms; case 16: return wrists; case 17: return torso; case 18: return waist; case 19: return stomach; case 20: return hips; case 21: return seatSize; case 22: return projection; case 23: return thighs; case 24: return calves; case 25: return legLength; case 26: return inseam; case 27: return legRatio; case 28: return handSize; case 29: return palmWidth; case 30: return fingers; case 31: return footLength; case 32: return footWidth; case 33: return ankles; case 34: return shoulderRoll; case 35: return slouch; case 36: return stance; default: return 0; } }
            public void Dial(int k, int v) { switch (k) { case 0: muscle = v; break; case 1: bodyFat = v; break; case 2: skeleton = v; break; case 3: contour = v; break; case 4: headSize = v; break; case 5: neckLength = v; break; case 6: neckWidth = v; break; case 7: shoulders = v; break; case 8: slope = v; break; case 9: chest = v; break; case 10: chestDepth = v; break; case 11: bust = v; break; case 12: bustShape = v; break; case 13: armLength = v; break; case 14: biceps = v; break; case 15: forearms = v; break; case 16: wrists = v; break; case 17: torso = v; break; case 18: waist = v; break; case 19: stomach = v; break; case 20: hips = v; break; case 21: seatSize = v; break; case 22: projection = v; break; case 23: thighs = v; break; case 24: calves = v; break; case 25: legLength = v; break; case 26: inseam = v; break; case 27: legRatio = v; break; case 28: handSize = v; break; case 29: palmWidth = v; break; case 30: fingers = v; break; case 31: footLength = v; break; case 32: footWidth = v; break; case 33: ankles = v; break; case 34: shoulderRoll = v; break; case 35: slouch = v; break; case 36: stance = v; break; } }
        }

        sealed class Build
        {
            public float size,figure,height,release;
            public float muscle, bodyFat, skeleton, contour, headSize, neckLength, neckWidth, shoulders, slope, chest, chestDepth, bust, bustShape, armLength, biceps, forearms, wrists, torso, waist, stomach, hips, seatSize, projection, thighs, calves, legLength, inseam, legRatio, handSize, palmWidth, fingers, footLength, footWidth, ankles, shoulderRoll, slouch, stance;
            public Build(Look s)
            {
                height=s.height>0?s.height:175;
                figure=s.figure==1||s.figure==2?s.figure:0;
                size=figure>0?(s.weight<0?s.weight/65f:s.weight*.01f):0;
                muscle = Mathf.Clamp(s.muscle, -100, 100) * .01f;
                bodyFat = Mathf.Clamp(s.bodyFat, -100, 100) * .01f;
                skeleton = Mathf.Clamp(s.skeleton, -100, 100) * .01f;
                contour = Mathf.Clamp(s.contour, 0, 100) * .01f;
                headSize = Mathf.Clamp(s.headSize, -100, 100) * .01f;
                neckLength = Mathf.Clamp(s.neckLength, -100, 100) * .01f;
                neckWidth = Mathf.Clamp(s.neckWidth, -100, 100) * .01f;
                shoulders = Mathf.Clamp(s.shoulders, -100, 100) * .01f;
                slope = Mathf.Clamp(s.slope, -100, 100) * .01f;
                chest = Mathf.Clamp(s.chest, -100, 100) * .01f;
                chestDepth = Mathf.Clamp(s.chestDepth, -100, 100) * .01f;
                release = s.bustSupport == 2 ? 1f : s.bustSupport == 1 ? .51f : 0f;
                bust = Mathf.Clamp(s.bust, -100, 100) * .01f;
                bustShape = Mathf.Clamp(s.bustShape, -100, 100) * .01f;
                armLength = Mathf.Clamp(s.armLength, -100, 100) * .01f;
                biceps = Mathf.Clamp(s.biceps, -100, 100) * .01f;
                forearms = Mathf.Clamp(s.forearms, -100, 100) * .01f;
                wrists = Mathf.Clamp(s.wrists, -100, 100) * .01f;
                torso = Mathf.Clamp(s.torso, -100, 100) * .01f;
                waist = Mathf.Clamp(s.waist, -100, 100) * .01f;
                stomach = Mathf.Clamp(s.stomach, -100, 100) * .01f;
                hips = Mathf.Clamp(s.hips, -100, 100) * .01f;
                seatSize = Mathf.Clamp(s.seatSize, -100, 100) * .01f;
                projection = Mathf.Clamp(s.projection, -100, 100) * .01f;
                thighs = Mathf.Clamp(s.thighs, -100, 100) * .01f;
                calves = Mathf.Clamp(s.calves, -100, 100) * .01f;
                legLength = Mathf.Clamp(s.legLength, -100, 100) * .01f;
                inseam = Mathf.Clamp(s.inseam, -100, 100) * .01f;
                legRatio = Mathf.Clamp(s.legRatio, -100, 100) * .01f;
                handSize = Mathf.Clamp(s.handSize, -100, 100) * .01f;
                palmWidth = Mathf.Clamp(s.palmWidth, -100, 100) * .01f;
                fingers = Mathf.Clamp(s.fingers, -100, 100) * .01f;
                footLength = Mathf.Clamp(s.footLength, -100, 100) * .01f;
                footWidth = Mathf.Clamp(s.footWidth, -100, 100) * .01f;
                ankles = Mathf.Clamp(s.ankles, -100, 100) * .01f;
                shoulderRoll = Mathf.Clamp(s.shoulderRoll, -100, 100) * .01f;
                slouch = Mathf.Clamp(s.slouch, -100, 100) * .01f;
                stance = Mathf.Clamp(s.stance, -100, 100) * .01f;
                {
                    float sum=Mathf.Abs(skeleton)+Mathf.Abs(muscle)+Mathf.Abs(bodyFat)+Mathf.Abs(chest)+Mathf.Abs(chestDepth)+Mathf.Abs(shoulders);
                    if(sum>2.65f) { float scale=2.65f/sum; skeleton*=scale; muscle*=scale; bodyFat*=scale; chest*=scale; chestDepth*=scale; shoulders*=scale; }
                }
                {
                    float sum=Mathf.Abs(bodyFat)+Mathf.Abs(stomach)+Mathf.Abs(waist)+Mathf.Abs(bustShape);
                    if(sum>2.3f) { float scale=2.3f/sum; bodyFat*=scale; stomach*=scale; waist*=scale; bustShape*=scale; }
                }
                {
                    float sum=Mathf.Abs(hips)+Mathf.Abs(seatSize)+Mathf.Abs(projection)+Mathf.Abs(thighs)+Mathf.Abs(calves)+Mathf.Abs(ankles);
                    if(sum>3.2f) { float scale=3.2f/sum; hips*=scale; seatSize*=scale; projection*=scale; thighs*=scale; calves*=scale; ankles*=scale; }
                }
                {
                    float sum=Mathf.Abs(legLength)+Mathf.Abs(legRatio)+Mathf.Abs(torso)+Mathf.Abs(inseam);
                    if(sum>2.1f) { float scale=2.1f/sum; legLength*=scale; legRatio*=scale; torso*=scale; inseam*=scale; }
                }
                {
                    float sum=Mathf.Abs(headSize)+Mathf.Abs(neckLength)+Mathf.Abs(neckWidth)+Mathf.Abs(slouch);
                    if(sum>2.0f) { float scale=2.0f/sum; headSize*=scale; neckLength*=scale; neckWidth*=scale; slouch*=scale; }
                }
                {
                    float sum=Mathf.Abs(slope)+Mathf.Abs(shoulderRoll)+Mathf.Abs(armLength)+Mathf.Abs(biceps)+Mathf.Abs(forearms)+Mathf.Abs(wrists);
                    if(sum>2.5f) { float scale=2.5f/sum; slope*=scale; shoulderRoll*=scale; armLength*=scale; biceps*=scale; forearms*=scale; wrists*=scale; }
                }
                if(figure!=1){
                    float sum=Mathf.Abs(handSize)+Mathf.Abs(palmWidth)+Mathf.Abs(fingers)+Mathf.Abs(wrists);
                    if(sum>2.3f) { float scale=2.3f/sum; handSize*=scale; palmWidth*=scale; fingers*=scale; wrists*=scale; }
                }
                {
                    float sum=Mathf.Abs(footLength)+Mathf.Abs(footWidth)+Mathf.Abs(stance);
                    if(sum>2.25f) { float scale=2.25f/sum; footLength*=scale; footWidth*=scale; stance*=scale; }
                }
            }
        }
        // Shared shape field. x,y include the legacy frame and weight, X,Y,Z are bind coordinates.
        // Unity uses a generated float equivalent. One continuous field keeps garment seams joined.
        static float ramp(float t){
            float v=Mathf.Min(1,Mathf.Max(0,t));
            return v*v*(3-2*v);
        }
        static float dome(float t){
            float v=Mathf.Max(0,1-t*t);
            return v*v;
        }
        static Vector3 bodyPoint(float x,float y,float z,float X,float Y,float Z,Build q,bool head,float fabric){
            float a=Mathf.Abs(X);
            float side=X<0?-1:1;
            float mid=Y-.029f;
            float central=1-ramp((a-.174f)/.098f);
            float neck=ramp((Z-1.57f)/.072f)*(1-ramp((Z-1.706f)/.064f));
            float skull=head?1:ramp((Z-1.674f)/.086f);
            float arms=ramp((a-.172f)/.115f)*ramp((Z-.99f)/.12f);
            float armStart=ramp((a-.188f)/.099f)*ramp((Z-1.01f)/.11f);
            float joint=armStart+(1-armStart)*ramp((Z-1.432f)/.088f)*ramp((a-.073f)/.169f);
            float trunk=central*(1-ramp((Z-1.575f)/.067f));
            float back=ramp((mid+.04f)/.08f);
            float front=1-back;
            float hm=q.headSize*.081f;
            float lean=.056f*q.slouch;
            float shoulderZ=-.024f*q.neckLength-.026f*q.headSize;
            float hipZ=.052f*q.legLength-.019f*q.torso;
            float waistZ=.039f*q.legLength-.034f*q.torso;
            float shinZ=.022f*q.legLength-.009f*q.torso-.037f*q.legRatio;
            float hipX=.009f*q.hips+.006f*q.skeleton;
            float form=q.contour;
            float feminine=q.figure==1?1:0;
            float masculine=q.figure==2?1:0;
            float shaped=feminine+masculine;
            float size=q.size;
            float fuller=Mathf.Max(0,size);
            float thin=Mathf.Min(0,size);
            
            // The legacy joint weights also touch the temples and the outer hip.
            // Confine the new offsets to the shoulder assembly and its descendants.
            float shoulderZone=(1-ramp((Z-1.643f)/.035f))*Mathf.Max(ramp((Z-1.104f)/.130f),ramp((a-.24f)/.115f));
            float shoulderX=.033f*q.shoulders+.014f*q.skeleton+.008f*q.muscle+.005f*q.bodyFat-.025f*form-.014f*feminine-.011f*masculine+.011f*size-shoulderZone*(.002f*feminine+.001f*size);
            float armT=Mathf.Max(0,.547f*(a-.258f)-.837f*(Z-1.57f));
            float lowerT=ramp((armT-.31f)/.27f);
            float stanceOffset=.038f*q.stance-.014f*form+.021f*size;
            float rootZ=shinZ*ramp((Z-.16f)/.375f)+(hipZ-shinZ)*ramp((Z-.535f)/.455f)+(waistZ-hipZ)*ramp((Z-.99f)/.142f)+(shoulderZ-waistZ)*ramp((Z-1.132f)/.433f);
            z+=rootZ+(shoulderZ-rootZ)*arms;
            z+=(hm*(Z-1.968f)-shoulderZ)*skull;
            y-=lean*(.22f*ramp((Z-1.04f)/.33f)+.48f*ramp((Z-1.37f)/.26f)+.30f*skull);
            y-=arms*(.70f-.22f*ramp((Z-1.04f)/.33f)-.48f*ramp((Z-1.37f)/.26f))*lean;
            x+=X*hm*skull;
            y+=mid*hm*skull;
            float radial=neck*(1-skull)*(1-ramp((a-.066f)/.080f))*(-.168f*form+.069f*size+.176f*q.neckWidth+.046f*q.skeleton+.054f*q.muscle+.071f*q.bodyFat);
            x+=X*radial;
            y+=mid*radial;
            if(head)return new Vector3(x,y,z);
            // Move the arm origins and the attached mesh together. Radial growth is perpendicular to the humerus.
            x+=side*shoulderX*joint;
            // Support the acromion across the clavicle. The source cap lies medial to
            // the joint and loses its outer contour when the arm rotates down.
            float cap=dome((a-.241f)/.134f)*dome((Z-1.573f)/.135f);
            float ridge=dome((a-.22f)/.139f)*dome((Z-1.61f)/.103f);
            float bareCap=fabric>.865f?1:0;
            // On the fitted cut carry width across the clavicle, then let the arm
            // drop naturally, without scaling the deltoid like the whole rib cage.
            float insert=dome((a-.238f)/.104f)*dome((Z-1.499f)/.106f);
            x+=side*bareCap*(cap*((.010f-.010f*fuller)*feminine+.006f*masculine)+.015f*insert*feminine);
            z-=(.023f*q.slope+.013f*form-.008f*feminine*shoulderZone)*joint;
            z+=ridge*bareCap*((.011f-.002f*fuller)*feminine+.001f*masculine);
            z+=bareCap*insert*(.016f*feminine+.008f*masculine);
            y-=joint*(.042f*q.shoulderRoll-shoulderZone*(.014f*feminine+.005f*masculine));
            // Fill the rear hollow and blend the two high vertices where the
            // sleeveless arm joins the shoulder. Keep the pivot inside the cap.
            float rear=dome((a-.245f)/.093f)*dome((Z-1.583f)/.062f)*ramp((Y-.008f)/.038f);
            y+=bareCap*shaped*rear*(.001f+.013f*ramp((Z-1.55f)/.055f)-.009f*ramp((Y-.046f)/.041f));
            y-=back*cap*bareCap*(.005f*feminine+.004f*masculine);
            x+=side*.089f*q.armLength*(a-.258f)*arms;
            z+=.089f*q.armLength*(Z-1.57f)*arms;
            float elb=ramp((armT-.25f)/.11f);
            float axis=.852f*(a-.258f)+.522f*(Z-1.57f);
            float axisLow=.791f*(a-.423f)+.612f*(Z-1.301f);
            float bulge=dome((armT-.166f)/.178f)*(.257f*q.biceps+.143f*q.muscle+.093f*q.bodyFat)+dome((armT-.413f)/.135f)*(.205f*q.forearms+.092f*q.muscle+.065f*q.bodyFat);
            float radius=arms*(bulge-form*(.119f+.081f*dome((armT-.340f)/.107f))+.039f*q.skeleton+.082f*q.wrists*ramp((armT-.4f)/.098f))*(1-ramp((armT-.48f)/.067f));
            x+=side*radius*((1-elb)*.852f*axis+elb*.791f*axisLow);
            z+=radius*((1-elb)*.522f*axis+elb*.612f*axisLow);
            y+=radius*(Y-.056f+.036f*lowerT);
            // A softer cross-section from the shoulder cap to the wrist. Keep cuff rings,
            // skeleton and hard accessories at their original indices and centres.
            float limb=arms*shaped*(1-ramp((armT-.459f)/.081f));
            float bare=limb*ramp((armT-.014f)/.104f)*(fabric>.865f ? 1 : ramp((armT-.175f)/.106f));
            float axisN=(1-elb)*axis+elb*axisLow;
            float centerN=-.003f-.005f*ramp((armT-.035f)/.135f)-.002f*lowerT;
            float centerY=.044f-.023f*lowerT;
            float n=axisN-centerN;
            float alongY=Y-centerY;
            float ray=Mathf.Max(.014f,Mathf.Sqrt(n*n+alongY*alongY));
            float roundArm=.034f+.005f*dome((armT-.143f)/.17f)-.002f*dome((armT-.286f)/.084f)+.003f*dome((armT-.365f)/.073f)-.007f*ramp((armT-.398f)/.122f);
            float maleArm=masculine*(.215f-.14f*lowerT);
            float desired=roundArm*(.972f+maleArm+(.228f-.146f*lowerT-.077f*shoulderZone*(1-ramp((armT-.218f)/.112f)))*fuller+(.067f+.063f*masculine)*thin);
            float correct=bare*(.75f*(desired/ray-1)+.062f*form);
            float soften=limb*(.064f*fuller+.042f*masculine*thin-.034f*feminine-.038f*masculine*lowerT);
            x+=side*(correct*n+soften*axisN)*(.852f-.061f*elb);
            z+=(correct*n+soften*axisN)*(.522f+.09f*elb);
            y+=(correct+soften)*alongY;
            // Blend the athletic build in through Muscle alone. Use two different
            // contours for the deltoid and forearm, leaving the joint and cuff free.
            float strength=shaped*ramp(q.muscle/.94f);
            float power=masculine*strength;
            float training=feminine*strength;
            float lateral=ramp((a-.171f)/.093f);
            float muscleCap=bareCap*strength*dome((a-.264f)/.137f)*dome((Z-1.568f)/.131f);
            x+=side*muscleCap*lateral*(.029f*masculine+.016f*feminine);
            z+=muscleCap*(.018f*masculine+.002f*feminine);
            y+=muscleCap*alongY*(.27f*masculine+.09f*feminine);
            float traps=power*ramp((a-.063f)/.042f)*dome((a-.118f)/.091f)*dome((Z-1.631f)/.083f);
            z+=traps*.016f;
            y+=mid*traps*.054f;
            float armTone=dome((armT-.152f)/.137f)+.39f*dome((armT-.383f)/.129f);
            float definition=limb*(power*.202f+training*.161f)*(armTone+.47f*dome((armT-.294f)/.079f))*(bareCap>.5f?1:.48f);
            x+=side*definition*n*(.852f-.061f*elb);
            y+=definition*alongY;
            z+=definition*n*(.522f+.09f*elb);
            // Torso, including a pair of softly blended front volumes and a separately adjustable abdomen.
            float bulk=ramp((q.bodyFat-.28f)/.62f);
            x+=X*(.107f*bulk*dome((Z-1.208f)/.449f)*central);
            y+=mid*(.068f*bulk*dome((Z-1.208f)/.449f)*central);
            float chest=dome((Z-1.443f)/.215f)*trunk;
            float fullness=ramp((q.stomach+.46f*q.bodyFat-.2f)/.55f);
            float belly=dome((Z-1.18f-.017f*fullness)/(.208f+.083f*fullness))*trunk;
            float rib=dome((Z-1.346f)/.333f)*trunk;
            x+=X*(chest*(.173f*q.chest+.075f*q.muscle)+belly*(.181f*q.waist+.105f*q.bodyFat-.053f*q.muscle)+rib*(.054f*q.bodyFat+.076f*q.skeleton));
            y+=mid*(chest*(.06f*q.chest+.16f*q.chestDepth+.112f*q.muscle)+belly*(.102f*q.waist+.134f*q.bodyFat-.071f*q.muscle)+rib*.063f*q.skeleton);
            // Fit the rib cage and waist independently of the upper arms. A loose top bridges the underbust.
            float fit=Mathf.Min(1,Mathf.Max(0,fabric));
            float pressure=fit>0 ? .68f+.32f*fit:1;
            float bust=Mathf.Max(0,q.bust);
            float chestForm=form*pressure;
            float curve=dome((Z-1.213f)/.177f);
            float core=1-ramp((a-.181f)/.065f);
            float trunkBand=ramp((Z-.986f)/.162f)*(1-ramp((Z-1.475f)/.132f));
            x-=X*core*chestForm*(.017f*trunkBand+.112f*dome((Z-1.225f)/.133f)-.005f*dome((Z-1.326f)/.081f));
            y-=mid*core*chestForm*(.128f*trunkBand+.119f*curve+.012f*dome((Z-1.315f)/.085f));
            float topZone=fit>0 ? ramp((Z-1.035f)/.129f)*(1-ramp((Z-1.499f)/.103f)) : 0;
            float cloth=topZone*(1-ramp((a-.176f)/.057f));
            float around=Mathf.Min(1,Mathf.Sqrt((X/.181f)*(X/.181f)+(mid/.142f)*(mid/.142f)));
            float norm=Mathf.Max(.65f,Mathf.Sqrt((X/.181f)*(X/.181f)+(mid/.142f)*(mid/.142f)));
            float roundness=cloth*(.39f*form+.29f*bust)*ramp((around-.53f)/.36f)*fit;
            x+=X*(1/norm-1)*roundness;
            y+=mid*(1/norm-1)*roundness;
            // Separate the upper slope, supported front and lower drape. Limit lateral growth
            // near the armhole, where inflating the entire rib cage used to merge the arms.
            float rise=Z-1.450f-.033f*q.bustShape+.009f*bust;
            float upperHalf=.160f+.019f*bust+.024f*(1-fit);
            float lowerHalf=.129f+.013f*bust+.055f*(1-fit);
            float cupZ=rise/(rise>0 ? upperHalf : lowerHalf);
            float swell=1-ramp((Mathf.Abs(cupZ)-.036f)/.964f);
            float center=.085f+.008f*bust;
            float sideArc=dome((a-center)/(.110f+.012f*bust));
            float bridge=1-(.112f+.348f*fit)*(1-sideArc);
            float contact=(1-ramp((mid+.108f)/.158f))*(1-ramp((a-.125f)/.082f));
            float tension=fit>0 ? 1-ramp((Z-1.561f)/.071f) : 0;
            float growth=bust*(.082f-.010f*fit+.007f*bust);
            y-=tension*contact*swell*(growth*bridge+.035f*Mathf.Min(0,q.bust));
            float edge=ramp((a-.065f)/.093f)*(1-ramp((a-.178f)/.057f));
            x+=side*tension*edge*(1-ramp((mid+.041f)/.102f))*swell*bust*(.017f+.005f*fit+.004f*bust);
            // Through the side seam, taper rib to waist without pinching the sleeve.
            x-=X*tension*core*form*(.028f+.011f*fit)*dome((Z-1.394f)/.19f);
            float drop=ramp((-rise-.028f)/.105f)*ramp((Z-.942f)/.120f);
            float ease=.006f+.052f*(1-fit);
            float panel=tension*drop*contact*bust;
            y-=panel*ease*(.33f+.67f*ramp((Z-1.063f)/.243f));
            y-=tension*contact*bust*(.012f+.017f*(1-fit))*dome((Z-1.335f-.025f*q.bustShape)/.114f);
            x+=X*panel*(1-fit)*.075f;
            y-=tension*front*trunk*.007f*q.bustShape*dome((Z-1.443f)/.145f)*(Z-1.443f)/.087f;
            y-=front*belly*((.061f-.018f*fullness)*q.stomach+(.033f-.009f*fullness)*q.bodyFat+.007f*q.skeleton);
            // The two foundations use different size curves. The waist and upper legs
            // carry most of the variation while the selected muscle and bust stay independent.
            float trunkSize=core*ramp((Z-.95f)/.153f)*(1-ramp((Z-1.489f)/.125f));
            float belt=dome((Z-1.189f)/.258f);
            float span=thin*(.091f-.050f*belt)+fuller*(.139f+(.131f+.019f*masculine)*belt);
            float taper=masculine*.019f*dome((Z-1.169f)/.235f);
            x+=X*trunkSize*(span-taper-.028f*feminine);
            y+=mid*trunkSize*(span*.72f-.049f*feminine);
            // More size on an athletic frame adds breadth through the waist.
            // Preserve a separate forward response for Stomach and Body Fat.
            float athleticBelt=power*front*fuller*belt;
            y-=front*belt*core*fuller*(.012f+.025f*masculine);
            y+=athleticBelt*(.032f*core-.106f*mid*trunkSize)*ramp((Z-1.034f)/.164f);
            float seatBand=dome((Z-.938f)/.254f)*(1-ramp((a-.255f)/.078f));
            x+=X*seatBand*size*(.099f+.005f*feminine-.035f*strength*fuller);
            float waistband=shaped*(fabric<0 ? ramp((Z-.995f)/.096f) : 0);
            x-=X*waistband*(.058f-.030f*size);
            y-=mid*waistband*.079f;
            y+=mid*seatBand*size*.117f;
            y+=back*seatBand*size*(.008f+.007f*feminine);
            // The jersey bottom falls into the waistband rather than flaring into the arms.
            float seam=fit>0 ? shaped*core*(1-ramp((Z-1.069f)/.118f))*ramp((Z-.983f)/.067f) : 0;
            x-=X*seam*(.054f-.032f*size+.021f*masculine);
            y-=mid*seam*.035f;
            // Hip, seat, leg. Blend from whole-pelvis shaping to each leg's local centre.
            float pelvic=dome((Z-.956f)/.247f);
            float haunch=dome((Z-.925f)/.179f);
            float legX=.149f-.007f*ramp((Z-.124f)/.413f)-.022f*ramp((Z-.537f)/.47f);
            float alongLeg=1-ramp((Z-.215f)/.791f);
            float inner=ramp(a/.108f);
            x+=side*inner*(stanceOffset*alongLeg+hipX*ramp((Z-.48f)/.515f)*(1-ramp((Z-1.019f)/.19f)));
            x+=X*pelvic*(1-arms)*(.004f*form+.097f*q.hips+.034f*q.skeleton+.044f*q.bodyFat+.045f*q.seatSize);
            x+=X*core*form*.013f*dome((Z-1.102f)/.094f);
            x-=X*core*form*fit*.062f*dome((Z-1.074f)/.077f);
            x-=X*.028f*form*dome((Z-1.117f)/.139f)*core;
            x+=side*inner*form*(-.014f*dome((Z-.714f)/.346f)-.011f*dome((Z-.503f)/.186f));
            y+=mid*pelvic*(1-arms)*(.046f*q.hips+.038f*q.skeleton+.06f*q.bodyFat);
            y+=back*haunch*(.043f*q.projection+.023f*q.seatSize+.014f*q.muscle);
            z+=.039f*q.inseam*dome((Z-.857f)/.158f)*(1-ramp(a/.16f));
            float thigh=dome((Z-.771f)/.245f)*(.17f*q.thighs+.087f*q.muscle+.084f*q.bodyFat+.035f*q.skeleton);
            float calf=dome((Z-.365f)/.212f)*(.204f*q.calves+.097f*q.muscle+.051f*q.bodyFat+.038f*q.skeleton);
            float shin=dome((Z-.177f)/.127f)*(.135f*q.ankles+.034f*q.skeleton);
            float widen=thigh+calf+shin+form*( .036f*dome((Z-.811f)/.197f)-.027f*dome((Z-.51f)/.124f)-.087f*dome((Z-.193f)/.09f));
            x+=side*(a-legX)*widen*inner;
            y+=(Y-.036f)*widen;
            x+=side*.016f*thigh*inner;
            float legBulk=size*((.155f-.043f*strength*fuller)*dome((Z-.78f)/.264f)+.134f*dome((Z-.366f)/.264f)+.132f*dome((Z-.527f)/.165f));
            x+=side*inner*((a-legX)*legBulk+.009f*size*dome((Z-.749f)/.233f));
            y+=(Y-.036f)*legBulk;
            float foot=1-ramp((Z-.147f)/.095f);
            x+=side*(a-.149f)*.139f*q.footWidth*foot;
            y+=(Y-.057f)*.122f*q.footLength*foot;
            // Guide the rotating cuff into the arm without displacing the skeletal anchors.
            if(q.figure==1 && fabric>0){
             float guide=arms*ramp((a-.276f)/.050f)*ramp((armT-.145f)/.139f)*(1-ramp((armT-.449f)/.058f));
             float shift=(.0085f+.0026f*fuller+.0025f*training)*guide;
             x+=side*.791f*shift;
             z+=.612f*shift;
             y+=guide*(.019f-.012f*ramp((armT-.313f)/.107f)+(.16f-.075f*fuller-.05f*training)*alongY+.006f*fuller+.002f*training);
            }
            // Garment contours in bind space. Body length, hip height and knee height
            // stay in the same field for the skeleton, accessories and fabric.
            if(feminine>0){
             float fc=form*feminine;
             float fcTight=ramp((fit-.33f)/.64f);
             float fcLine=fc*(1-.4f*fullness-.24f*fuller);
             float fcLift=.033f*fc*(1-.39f*Mathf.Max(0,q.legLength))*(1-arms);
             z+=fcLift*(.69f*ramp((Z-.205f)/.358f)+.31f*ramp((Z-.562f)/.358f))*(1-ramp((Z-1.137f)/.43f));
             // A continuous outer envelope with two lower arcs. The tank bridges
             // the sternum while a loose garment falls farther away from the ribs.
             float fcSternum=dome(a/.051f);
             float fcSide=dome((a-.097f)/.079f);
             float fcFwd=(1-ramp((mid+.104f)/.115f))*(1-ramp((a-.123f)/.072f));
             float fcPeak=1.431f+.032f*q.bustShape-.009f*bust;
             float fcU=(a-.090f)/(.105f+.013f*bust);
             float fcV=(Z-fcPeak)/(Z>fcPeak ? .148f+.020f*bust : .097f+.012f*bust);
             float fcBall=1-fcV*fcV-.68f*fcU*fcU;
             float fcRound=Mathf.Sqrt(.5f*(fcBall+Mathf.Sqrt(fcBall*fcBall+.025f))+.012f)-.11f;
             float fcPad=ramp((Z-fcPeak+.122f)/.067f)*(1-ramp((Z-fcPeak-.007f)/.162f));
             float fcBulge=(.074f+.012f*bust)*fcRound+.012f*fcPad*(1-.38f*fcSternum)+(.020f*fcSide-.008f*fcSternum)*dome((Z-fcPeak)/.124f);
             float fcBodice=fcTight*fc*bust*ramp((Z-1.187f)/.076f)*(1-ramp((Z-1.557f)/.059f));
             float fcFold=dome((Z-fcPeak+.103f-.024f*fcSternum-.027f*ramp((a-.107f)/.058f))/.049f);
             y+=fcBodice*(contact*swell*(.082f-.010f*fit+.007f*bust)*bridge-fcFwd*(fcBulge-.010f*fcFold));
             // Draw the sides in under the arm. Width peaks at the outside of
             // each cup and recedes to the lower ribcage, before the natural waist.
             float fcArc=dome((Z-fcPeak)/.096f);
             float fcLateral=ramp((a-.078f)/.088f)*(1-ramp((a-.18f)/.063f));
             x+=side*fcLateral*fcBodice*(-.003f*fcArc-.009f*dome((Z-1.34f)/.083f))*front;
             float fcWaist=dome((Z-1.242f)/.139f);
             float fcRib=dome((Z-1.359f)/.096f);
             float fcHem=dome((Z-1.091f)/.087f);
             float fcTop=fit>0 ? .32f+.68f*fcTight : 0;
             x-=X*core*fcLine*((.036f+.052f*fcTop)*fcWaist+.033f*fcRib+.073f*fcTop*fcHem);
             y-=mid*core*fcLine*(.042f*fcWaist+.052f*fcRib+.043f*fcTop*fcHem);
             y-=back*core*fcLine*(.009f*dome((Z-1.195f)/.147f)+.006f*dome(a/.059f)*dome((Z-1.358f)/.245f));
             y-=front*core*fcLine*.006f*dome((Z-1.092f)/.101f);
             // Spread the seat between the pelvis and upper thigh, retaining
             // support under the widest section even on the lean settings.
             float fcRear=ramp((mid-.004f)/.093f)*(1-ramp((a-.184f)/.092f));
             float fcSeat=.904f+.019f*q.projection+.011f*q.seatSize;
             float fcPair=dome((a-.100f)/.117f);
             float fcFull=dome((Z-fcSeat)/(Z>fcSeat ? .179f : .184f));
             float fcBase=.802f+.023f*ramp((a-.125f)/.080f);
             float fcReturn=dome((Z-fcBase)/.087f);
             float fcPelvis=fc*(1-.15f*fuller)*(1-ramp((a-.249f)/.064f));
             float fcSeatGain=.002f+.008f*q.projection+.005f*q.seatSize;
             y+=fcRear*fcPelvis*(fcFull*(fcSeatGain+.013f*fcPair-.011f*dome(a/.045f))-.004f*fcReturn*(.56f+.44f*fcPair));
             x+=side*inner*fcPelvis*(.005f*dome((Z-.853f)/.161f)-.006f*dome((Z-.998f)/.101f));
             y+=fcPelvis*ramp((mid-.026f)/.078f)*(.004f*dome((Z-.765f)/.154f)-.012f*dome((Z-.926f)/.141f));
             y-=fcPelvis*front*.011f*dome((Z-.801f)/.125f)*inner;
             float fcKnee=dome((Z-.531f)/.101f);
             x-=side*inner*fc*(a-legX)*.060f*fcKnee;
             y-=fc*(Y-.036f)*.094f*fcKnee;
            }
            // Chest and upper back in resting space. Fitted cloth follows the lower
            // pectoral edge. Loose layers bridge the centre and soften the fold.
            if(power>0){
             float mvOut=power*(.80f+.20f*fit);
             float mvTight=.31f+.69f*fit;
             float mvCore=1-ramp((a-.176f)/.081f);
             float mvPecFront=(1-ramp((mid+.117f)/.111f))*(1-ramp((a-.123f)/.104f));
             float mvEdge=1.402f+.008f*dome(a/.056f)+.024f*ramp((a-.095f)/.112f);
             float mvShelf=ramp((Z-mvEdge)/(.087f-.040f*fit))*(1-ramp((Z-1.507f)/.110f));
             float mvCenter=dome(a/.045f);
             float mvPec=dome((a-.088f)/.146f);
             float mvFold=dome((Z-mvEdge+.009f)/.044f);
             y-=mvOut*mvPecFront*(mvShelf*(.009f+.018f*mvPec-.019f*mvCenter*mvTight)+.012f*dome((Z-1.524f)/.106f)-.005f*dome((Z-1.402f)/.111f)-.009f*mvFold*mvTight+.017f*dome((Z-1.236f)/.150f));
             // Spread the pectoral plane from the collar to the upper abdomen.
             // Keep a shallow sternum and avoid a second crease below the pecs.
             float mvPlane=.023f*dome((Z-1.468f)/.104f)+.004f*dome((Z-1.495f)/.068f);
             float mvRibs=.011f*dome((Z-1.385f)/.092f)+.008f*dome((Z-1.285f)/.131f);
             y+=mvOut*mvPecFront*(mvPlane*(1-.43f*mvCenter)-mvRibs);
             float mvHigh=ramp((Z-1.092f)/.329f)*(1-ramp((Z-1.479f)/.119f));
             float mvLat=mvHigh*(.81f+.19f*back);
             float mvLow=ramp((Z-.881f)/.191f)*(1-ramp((Z-1.068f)/.079f));
             float mvTaper=(.140f-.041f*fuller)*mvLow;
             x+=X*power*mvCore*(.155f*mvLat-.031f*dome((Z-1.167f)/.180f)-mvTaper-.072f*dome((Z-.920f)/.147f));
             y+=mid*power*mvCore*(.064f*back*mvHigh-.047f*mvLow-.054f*dome((Z-.933f)/.174f));
             // Ease the shoulder down from the neck, and carry the deltoid laterally.
             float mvCap=power*cap;
             z-=.019f*traps+.015f*mvCap;
             float mvRoom=power*arms*(1-ramp((armT-.19f)/.31f));
             x+=side*(.021f*mvRoom+.007f*mvCap*lateral);
             float mvArm=limb*power*(.47f+.53f*bareCap);
             float mvPeak=dome((armT-.174f)/.119f);
             float mvTri=dome((armT-.120f)/.144f);
             float mvCrook=dome((armT-.303f)/.061f);
             float mvRad=mvArm*(.106f*mvPeak+.053f*mvTri-.072f*mvCrook-.046f*dome((armT-.095f)/.055f));
             x+=side*mvRad*n*(.852f-.061f*elb);
             z+=mvRad*n*(.522f+.09f*elb);
             y+=mvArm*alongY*(.197f*mvPeak*(1-ramp((alongY+.012f)/.038f))+.132f*mvTri*ramp((alongY+.011f)/.038f)-.091f*mvCrook);
            }
        // On close-fitting cuts, blend toward the less deformable fabric
            // response near maximum size, especially at the limits of lift.
            float freeAmount=1-ramp((bust-.83f)/.17f)*(.05f+.38f*ramp((q.bustShape*q.bustShape-.28f)/.72f));
            // The supported surface follows a common rib cage and
            // two supported arcs. Parameterize the fabric by its angle in the
            // original section so panel and UV seams share the same curvature.
            if(feminine>0 && fabric>.86f && a<.243f && Z<1.60f && Z>1.01f){
             float cvFit=ramp((fabric-.86f)/.135f)*form;
             float cvRib=ramp((Z-1.214f)/.209f);
             float cvLow=1-ramp((Z-1.046f)/.179f);
             float cvUpper=ramp((Z-1.515f)/.085f);
             float cvLowBack=dome((Z-1.209f)/.164f);
             float cvRadius=Mathf.Max(.004f,Mathf.Sqrt(X*X+1.57f*mid*mid));
             float cvSpace=ramp((cvRadius-.070f)/.083f);
             float cvMask=cvFit*cvSpace*(1-ramp((a-.169f)/.049f))*(1-cvUpper)*ramp((Z-1.019f)/.048f);
             float cvX=a/cvRadius;
             float cvY=1.252997f*mid/cvRadius;
             float cvWaist=1.218f;
             float cvBand=dome((Z-cvWaist)/.183f);
             float cvShift=.022f-.012f*cvBand+.003f*cvRib+.006f*cvLow;
             float cvSide=.128f+.005f*cvRib+.032f*cvLow+.037f*q.waist*cvBand+.023f*q.chest*cvRib+.013f*q.skeleton+.017f*q.bodyFat+.012f*q.muscle+.012f*q.hips*cvLow;
             float cvSize=.019f*thin+.032f*fuller+.015f*fuller*cvBand;
             float cvWidth=cvSide+cvSize;
             float cvDeep=.090f+.019f*cvRib+.023f*cvLow+.012f*q.waist*cvBand+.018f*q.chestDepth*cvRib+.014f*q.bodyFat+.007f*q.skeleton+.014f*q.muscle+.72f*cvSize;
             float cvBase=cvShift+cvY*cvDeep-.006f*back*cvLowBack-front*(.040f*q.stomach+.017f*q.bodyFat+.011f*fuller)*cvBand;
             float cvZ=Z-1.467f-.024f*q.bustShape+.003f*bust;
             float cvHeight=cvZ/(cvZ>0 ? .113f+.018f*bust : .083f+.015f*bust);
             float cvTip=ramp((cvZ+.031f)/.138f);
             float cvTheta=(cvX-.515f)/(.563f-.084f*cvTip);
             float cvR=1-cvHeight*cvHeight-cvTheta*cvTheta;
             float cvDome=Mathf.Sqrt(.5f*(cvR+Mathf.Sqrt(cvR*cvR+.016f))+.0064f)-.080f;
             float cvRing=(cvZ+.012f)/(cvZ>-.012f ? .106f+.011f*bust : .069f+.010f*bust);
             float cvWing=1-cvRing*cvRing;
             float cvEdge=Mathf.Sqrt(.5f*(cvWing+Mathf.Sqrt(cvWing*cvWing+.015f))+.0064f)-.080f;
             float cvFacing=1-ramp((cvY+.58f)/.59f);
             float cvUnder=dome((cvZ+.094f-.026f*dome(cvX/.33f)-.027f*ramp((cvX-.71f)/.28f))/.038f);
             float cvScale=bust*(.94f+.085f*fuller);
             float cvOuter=(.077f*cvScale+.001f)*cvEdge*(1-.28f*cvTip)*(1-ramp((cvY+.382f)/.485f));
             float cvChestX=side*cvX*(cvWidth+cvOuter);
             float cvRise=.142f*cvDome+.008f*dome((cvX-.62f)/.32f)*dome(cvZ/.097f)-.010f*dome(cvX/.20f)*dome(cvZ/.10f);
             float cvChestY=cvBase-cvFacing*(cvScale*(cvRise-.012f*cvUnder)+.032f*Mathf.Min(q.bust,0)*dome(cvZ/.123f));
             x+=(cvChestX-x)*cvMask;
             y+=(cvChestY-y)*cvMask;
             // Construct a second cloth surface directly in section space. The
             // shirt follows a lower, laterally separated pair of volumes. The
             // outside and the bridge move with them, right round to the side seam.
             if(q.release>0 && bust>0){
              float freeFull=ramp((bust-.73f)/.27f);
              float freeZ=cvZ+.019f+.050f*bust+.003f*fuller-.010f*freeFull;
              float freeLobe=dome((cvX-.594f)/.395f);
              float freeArc=freeZ-.014f*(1-freeLobe);
              float freeV=freeArc/(freeArc>0 ? .154f+.021f*bust : .088f+.015f*bust+.007f*freeFull);
              float freeHigh=ramp(freeZ/.143f);
              float freeBottom=ramp(-freeZ/.086f);
              float freeCenter=.650f+.028f*freeBottom-.060f*freeHigh;
              float freeAngle=(cvX-freeCenter)/(.508f-.048f*freeHigh+.016f*freeBottom);
              float freeR=1-freeV*freeV-freeAngle*freeAngle;
              float freeRound=Mathf.Sqrt(.5f*(freeR+Mathf.Sqrt(freeR*freeR+.028f))+.010f)-.100f;
              float freeArch=freeRound*(1-(.68f-.135f*freeFull)*freeHigh);
              float freeSternum=1-ramp(cvX/.46f);
              float freeBridge=-.003f*freeSternum*dome((freeZ-.014f)/.131f);
              float freeProfile=(.109f+.020f*dome((cvX-.634f)/.29f)-.012f*freeFull)*freeArch+freeBridge+.006f*dome((freeArc+.098f)/.075f);
              float freeWing=1-freeV*freeV;
              float freeEdge=Mathf.Sqrt(.5f*(freeWing+Mathf.Sqrt(freeWing*freeWing+.04f))+.012f)-.1095f;
              float freeSpan=(.070f-.008f*freeFull)*freeEdge*(1-.78f*freeHigh)*(1-ramp((cvY+.39f)/.51f));
              float freeOuter=side*cvX*(cvWidth+cvScale*freeSpan);
              float freeDepth=cvBase-cvFacing*cvScale*freeProfile;
              float freeMix=freeAmount*q.release*(1-ramp((a-.104f)/.072f))*ramp((Z-1.300f)/.061f)*(1-ramp((Z-1.550f)/.050f));
              // Keep the replacement surface continuous through the side seam.
              // Fade to the armhole separately to leave the sleeve head anchored.
              float freeWrap=freeAmount*q.release*ramp((Z-1.291f)/.056f)*(1-ramp((Z-1.443f-.007f*freeFull)/.079f));
              float sideMix=freeMix+freeWrap*ramp((a-.104f)/.072f);
              x+=cvMask*sideMix*(freeOuter-cvChestX);
              float depthMix=freeMix+freeWrap*ramp((a-.104f)/.072f)*(1-ramp((a-.132f)/.047f))*(1-ramp((Z-1.403f-.025f*freeFull)/.087f));
              y+=cvMask*depthMix*(freeDepth-cvChestY);
              // Ease the outermost diagonal as the fullest fitting approaches the arm.
              float panelEase=freeFull*cvMask*q.release*ramp((q.bustShape+.89f)/.78f)*dome((a-.165f)/.049f)*dome((Z-1.526f)/.078f)*(1-ramp((mid+.077f)/.034f));
              y+=.024f*panelEase;
              x-=side*.008f*panelEase;
             }
            }
            // Support the front along an inclined upper panel, then roll it
            // back over the ribs. Keep the paired lateral arcs in front view.
            if(feminine>0 && fabric>.86f && Z>1.14f && Z<1.67f){
             float ptFit=ramp((fabric-.86f)/.135f)*form;
             float ptFace=(1-ramp((mid+.077f)/.077f))*(1-ramp((a-.126f)/.068f));
             float ptZ=Z-1.467f-.024f*q.bustShape+.003f*bust;
             float ptRise=.011f+.030f*ramp((ptZ+.004f)/.085f);
             float ptRoll=-.004f*dome((ptZ+.048f)/.052f);
             float ptCap=(ptRise+ptRoll)*ramp((ptZ+.091f)/.031f)*(1-ramp((Z-1.558f)/.108f))*(1-ramp((Z-1.611f)/.036f));
             float ptRib=.020f*dome((Z-1.286f)/.106f);
             float ptFree=freeAmount*q.release*(1-ramp((a-.104f)/.072f))*ramp((Z-1.300f)/.061f)*(1-ramp((Z-1.550f)/.050f));
             y+=ptFit*ptFace*(Mathf.Min(1,bust*1.33f)*ptCap*(1-ptFree*(1-.57f*ramp((Z-1.495f)/.076f)-.23f*ramp((Z-1.535f)/.030f)))+ptRib*(1-.42f*fuller));
            }
            // Loose or partially fitted fabric bridges the surface beneath it.
            // Keep the arm seam, spine and waistband anchored.
            if(q.release>0 && bust>0 && fit>0 && Z>1.194f && Z<1.613f && a<.168f && mid<0){
             float drape=fit*(.45f+.55f*fit);
             float facing=(1-ramp((mid+.095f)/.095f))*(1-ramp((a-.096f)/.072f));
             float slack=q.release*bust*drape*facing*(1-freeAmount*feminine*form*ramp((fabric-.86f)/.135f));
             float axisZ=Z-.023f*q.bustShape;
             float upper=1-ramp((Z-1.472f)/.141f);
             float lower=ramp((Z-1.299f)/.134f);
             float settle=slack*upper*lower;
             float width=ramp(a/.082f);
             // Redistribute fullness toward the lower outer curve. With less
             // support the knit stretches over a longer, softer upper slope.
             float slopeBias=ramp((axisZ-1.420f)/.125f);
             float outside=dome((a-.100f)/.073f);
             x+=side*settle*width*(.008f-.010f*slopeBias);
             y+=settle*(.013f*slopeBias+.004f*(1-width)-.003f*outside*(1-slopeBias));
             // Continue forward over the short span between the lower curve and ribs.
             y-=slack*(.011f+.017f*(1-fit))*dome((axisZ-1.353f)/.114f)*ramp((Z-1.219f)/.117f);
             z-=settle*(.040f+.008f*width+.003f*fuller);
            }
            // Lean athletes retain a continuous rib cage and enough pelvic
            // support for their shoulders, even at minimum Size.
            if(feminine>0 && strength>0){
             float spThin=-thin*strength;
             float spZone=core*dome((Z-1.196f)/.183f);
             x+=X*spThin*(.050f*spZone+.061f*pelvic)+X*training*.032f*spZone;
             y+=mid*spThin*(.046f*spZone+.041f*pelvic);
             x-=side*spThin*(.014f*joint+.010f*cap*lateral);
             x-=side*spThin*limb*.108f*n*(.852f-.061f*elb);
             y-=spThin*limb*.084f*alongY;
             z-=spThin*limb*.108f*n*(.522f+.09f*elb);
             x+=side*spThin*inner*.007f*dome((Z-.796f)/.199f);
            }
            // Circuit leggings have their own section loops. Preserve their
            // tailored knee and ankle shapes when changing the pelvis or thigh.
            if(fabric< -1.5f){
             float lgFoot=1-ramp((Z-.15f)/.14f);
             float lgHip=ramp((Z-.75f)/.235f);
             float lgBelt=ramp((Z-.965f)/.145f);
             float lgFront=1-ramp((Y+.041f)/.106f);
             float lgThigh=dome((Z-.765f)/.276f);
             float lgCalf=dome((Z-.361f)/.19f);
             float lgSeat=dome((Z-.925f)/.181f)*(1-ramp((Z-1.068f)/.042f));
             float lgWaist=.021f*thin+.041f*fuller+.019f*q.waist+.008f*q.skeleton;
             float lgPelvis=.016f*(q.hips-.24f)+.014f*(q.seatSize-.22f)+.013f*q.bodyFat+.013f*q.skeleton+.027f*thin+.043f*fuller+.003f*q.muscle;
             float lgW=lgPelvis+(lgWaist-lgPelvis)*lgBelt;
             float lgLocal=.12f*size+.065f*q.muscle+.057f*q.bodyFat+.034f*q.skeleton+lgThigh*.15f*(q.thighs-.24f)+lgCalf*.22f*(q.calves-.13f)+lgFoot*.117f*q.ankles;
             float lgAxis=.149f-.007f*ramp((Z-.135f)/.386f)-.038f*ramp((Z-.546f)/.312f);
             float lgWalk=(stanceOffset*alongLeg+hipX*ramp((Z-.48f)/.515f)*(1-ramp((Z-1.019f)/.19f)));
             float lgVolume=(a-lgAxis)*lgLocal+(.008f*size+.010f*q.thighs)*lgThigh;
             float lgOuter=a*lgW/.19f;
             float lgSpread=ramp(a/.092f);
             x=X+side*lgSpread*(lgWalk+lgHip*lgOuter+(1-lgHip)*lgVolume);
             y=Y+(Y-.031f)*(lgHip*lgW*5.1f+(1-lgHip)*lgLocal)+lgSeat*back*(.048f*(q.projection-.19f)+.022f*(q.seatSize-.22f)+.014f*q.muscle)-lgBelt*lgFront*(.027f*q.stomach+.013f*fuller);
             // Taper the very end of the knit under the shoe collar.
             float lgTuck=1-ramp((Z-.086f)/.083f);
             x-=side*(a-.149f)*.21f*lgTuck;
             y-=(Y-.056f)*.24f*lgTuck;
            }
            // The bare midriff of the crop continues under the waistband.
            if(fabric>1 && fabric<1.015f && Z<1.21f && a<.246f){
             float apTuck=(1-ramp((a-.173f)/.069f))*(1-ramp((Z-1.093f)/.116f));
             x*=1-.245f*apTuck;
             y-=(y-.022f)*(.126f+.078f*front)*apTuck;
             y+=.006f*front*dome((Z-1.185f)/.107f);
            }
            // Unify the lower back of the jersey and the waistband. The seat
            // peaks below the belt and rolls under into the upper thigh.
            if(feminine>0 && form>0 && Z>.59f && Z<1.30f && a<.266f){
             float hpFit=fabric< -1.5f?1:ramp((fabric-.86f)/.135f);
             float hpRear=ramp((mid+.020f)/.084f)*(1-ramp((a-.158f)/.090f));
             float hpWaist=.014f*dome((Z-1.098f)/.16f)+.011f*dome((Z-1.098f)/.087f);
             float hpHigh=.017f*dome((Z-.958f)/.202f)+.024f*dome((Z-.944f)/.137f);
             float hpRoll=.006f*dome((Z-.834f)/.081f)+.004f*dome((Z-.775f)/.171f);
             float hpBlend=hpFit*form*(1-.19f*fuller);
             y-=hpBlend*hpRear*(hpHigh+hpRoll+hpWaist);
             if(fabric>.86f && fabric<=1)y-=hpBlend*hpRear*.004f*dome((Z-1.099f)/.066f);
             if(fabric< -1.5f){
              y-=hpBlend*.017f*dome((Z-.78f)/.155f)*(1-hpRear);
             }
            }
            // 1.02f denotes a fitted top tucked into Circuit leggings. Map
            // the shirt to the same ellipse as the top loop of the leggings,
            // easing into the natural waist and continuing just inside the belt.
            if(fabric>1.015f && Z<1.234f && a<.248f){
             float wbRise=ramp((Z-1.112f)/.119f);
             float wbMix=(1-wbRise)*(1-ramp((a-.174f)/.070f));
             float wbSize=.021f*thin+.041f*fuller+.019f*q.waist+.008f*q.skeleton;
             float wbRad=Mathf.Max(.003f,Mathf.Sqrt(X*X+1.68f*mid*mid));
             float wbX=X/wbRad;
             float wbY=1.296148f*mid/wbRad;
             float wbTuck=.984f-.109f*(1-ramp((Z-1.066f)/.052f))-.032f*ramp((Z-1.11f)/.085f);
             float wbSide=.143f*(1+wbSize/.19f)*wbTuck;
             float wbMove=stanceOffset*alongLeg+hipX*ramp((Z-.48f)/.515f)*(1-ramp((Z-1.019f)/.19f));
             float wbHalf=.097f*wbTuck;
             float wbDepth=.022f+wbHalf*wbY;
             float wbFront=1-ramp((wbDepth+.041f)/.106f);
             float wbBack=ramp((wbDepth-.009f)/.084f);
             float wbHip=.017f*dome((Z-.958f)/.202f)+.024f*dome((Z-.944f)/.137f)+.014f*dome((Z-1.098f)/.16f)+.011f*dome((Z-1.098f)/.087f);
             float wbRear=wbBack*feminine*form*(1-.19f*fuller)*wbHip;
             float wbFitY=wbDepth+(wbDepth-.031f)*wbSize*5.1f-wbRear-wbFront*(.027f*q.stomach+.013f*fuller);
             x+=wbMix*(wbX*wbSide+side*ramp((.143f*Mathf.Abs(wbX))/.092f)*wbMove-x);
             y+=wbMix*(wbFitY-y);
            }
            // Support the lower triceps and the elbow. A second, shallower arc
            // carries forearm volume towards the first fixed ring of the cuff.
            if(power>0 && fabric>0 && armT>.149f && armT<.513f){
             float faElbow=.0118f*dome((armT-.284f)/.134f);
             float faBelly=.0048f*dome((armT-.347f)/.089f);
             float faTaper=.008f*dome((armT-.417f)/.114f);
             float faCloth=.49f+.51f*ramp((fabric-.55f)/.34f);
             float faEnd=1-ramp((armT-.42f)/.093f);
             float faGain=power*(1+.09f*size)*arms*faCloth*faEnd/Mathf.Max(.037f,ray);
             float faWidth=faGain*(faElbow+faBelly+faTaper);
             float faDepth=faGain*(.92f*faElbow+.9f*faBelly+.77f*faTaper);
             x+=side*faWidth*n*(.852f-.061f*elb);
             z+=faWidth*n*(.522f+.09f*elb);
             y+=faDepth*alongY;
            }
            // The same field shapes the jaw, shirt neckline and spine. The sternum
            // sits lower than the nape so the neck fans into the shoulder girdle.
            if(shaped>0&&Z>1.508f&&Z<1.762f&&a<.230f){
             float nkFront=1-ramp((Y+.016f)/.069f);
             float nkRear=ramp((Y-.020f)/.046f);
             float nkJaw=1-ramp((Z-1.710f)/.043f);
             float nkGate=(1-ramp((a-.060f)/.060f))*(1-ramp((Mathf.Abs(mid)-.058f)/.045f));
             float nkBand=ramp((Z-1.578f)/.083f)*nkJaw*nkGate;
             float nkTrim=.105f*feminine+.162f*masculine+.052f*power+.031f*fuller;
             float nkBase=dome((Z-1.634f)/.105f)*(1-ramp((a-.125f)/.099f));
             float nkTrap=dome(a/.151f)*ramp((Y+.024f)/.044f)*(1-ramp((Y-.064f)/.056f));
             float nkCord=dome((a-.038f)/.022f)*dome((Y+.003f)/.054f);
             float nkRise=ramp((Z-1.635f)/.073f);
             float nkEdge=ramp((Y-.017f)/.050f)*ramp((a-.033f)/.043f)*dome((Z-1.658f)/.046f);
             x-=X*nkBand*(nkTrim-.035f*nkCord+.154f*nkRise-.033f);
             y+=nkBand*((.005f+.005f*masculine)*nkFront-.004f*nkRear-.005f*nkCord+.008f*nkRise);
             y-=nkBase*(.004f+.001f*feminine)*(1-ramp((Z-1.642f)/.058f));
             z+=nkBase*(.040f*nkTrap-.021f*nkEdge-.006f*nkFront*dome(a/.103f));
            }
        // Blend into the athletic male build with Muscle. Follow the same
            // collar, arm and leg axes for the joints and all clothing layers.
            if(power>0){
             float vtCut=ramp((fit-.53f)/.46f);
             float vtMass=power*(1-.09f*fuller);
             float vtFrame=ramp((Z-1.019f)/.192f)*(1-ramp((Z-1.579f)/.081f));
             float vtHigh=ramp((Z-1.217f)/.25f);
             float vtCenter=(1-ramp((a-.163f)/.084f))*vtFrame;
             float vtFront=1-ramp((Y+.07f)/.107f);
             // Bring the outside of the upper chest inward, lift the collar
             // line toward the base of the neck and keep a clear lower pec edge.
             x-=X*vtMass*vtCenter*(.061f+.055f*vtHigh)*(1-.27f*(1-vtCut)*(1-ramp((Z-1.495f)/.074f)));
             y-=mid*vtMass*vtCenter*(.078f+.048f*vtHigh);
             float vtPec=dome((a-.091f)/.103f);
             float vtPecBand=dome((Z-1.512f)/.113f);
             float vtRib=dome((Z-1.405f)/.064f);
             y+=vtMass*vtFront*vtCenter*(.007f*vtRib-.009f*vtPecBand*(.31f+.69f*vtPec));
             // Smooth the transition down to the navel and the top of the pants.
             float vtCore=(1-ramp((a-.137f)/.080f))*power;
             y+=vtCore*vtFront*((.022f+.008f*fuller)*dome((Z-1.342f)/.106f)
                           +(.010f+.008f*fuller)*dome((Z-1.275f)/.127f)
                           -.008f*dome((Z-1.109f)/.098f));
             float vtShoulder=ramp((a-.096f)/.18f)*ramp((Z-1.035f)/.302f)*(1-ramp((Z-1.588f)/.103f));
             float vtCollar=dome((Z-1.604f)/.10f)*(1-ramp((a-.048f)/.18f));
             z+=power*(.014f*vtCollar-.009f*vtShoulder);
             // The upper arm and wrist advance together. The additional span
             // follows each segment rather than stretching fingers or cuffs.
             float vtLine=Mathf.Max(vtShoulder,ramp((a-.204f)/.114f)*ramp((Z-.886f)/.181f));
             float vtUpper=.026f*Mathf.Min(1,armT/.316f);
             float vtLower=.042f*ramp((armT-.284f)/.183f);
             x+=side*power*(arms*(.522f*vtUpper+.612f*vtLower)-.061f*vtLine);
             z-=power*arms*(.852f*vtUpper+.791f*vtLower);
             // Round the deltoid into a slimmer humerus. The forearm is
             // fullest just below the elbow and recedes into the fixed cuff.
             float vtLimb=vtMass*limb*(.45f+.55f*vtCut);
             float vtHead=dome((armT-.040f)/.087f);
             float vtBiceps=dome((armT-.147f)/.151f);
             float vtElbow=dome((armT-.287f)/.076f);
             float vtFore=dome((armT-.367f)/.056f);
             float vtDistal=dome((armT-.438f)/.086f);
             float vtChange=vtLimb*(-.033f*vtHead-.374f*vtBiceps-.323f*vtElbow-.043f*vtFore-.085f*vtDistal-.120f*dome((armT-.225f)/.092f));
             x+=side*vtChange*n*(.852f-.061f*elb);
             z+=vtChange*n*(.522f+.09f*elb);
             y+=vtChange*alongY;
             // Align the forearm centreline with the animated cuff rings.
             float vtAlign=vtMass*arms*.017f*ramp((armT-.339f)/.096f);
             x+=side*.791f*vtAlign;
             z+=.612f*vtAlign;
             // Raise the knee and calf apex on the same scale in both legs.
             // The sole, ankle, pelvis and their shared edges remain planted.
             if(Z>.162f && Z<1.108f && a<.35f){
              float vtLeg=vtMass*ramp((Z-.162f)/.283f)*(1-ramp((Z-.537f)/.483f))*(1-ramp((a-.265f)/.075f));
              z+=.093f*vtLeg;
              float vtShin=dome((Z-.207f)/.179f);
              float vtKnee=dome((Z-.522f)/.099f);
              float vtCalf=dome((Z-.394f)/.104f);
              float vtThigh=dome((Z-.732f)/.196f);
              float vtNear=ramp(a/.083f);
              float vtPanel=fabric< -1.5f?1:.41f;
              float vtAxis=.149f-.007f*ramp((Z-.135f)/.386f)-.038f*ramp((Z-.546f)/.312f);
              float vtShape=vtMass*vtNear*vtPanel*(.075f*vtCalf-.189f*vtShin-.013f*vtKnee+.020f*vtThigh);
              x+=side*(a-vtAxis)*vtShape;
              y+=(Y-.036f)*vtShape;
              float vtSeat=ramp((Y-.025f)/.109f)*ramp((Z-.701f)/.215f)*(1-ramp((Z-.94f)/.157f));
              y-=vtSeat*vtMass*vtPanel*.035f;
              x-=side*vtMass*vtNear*vtPanel*.005f*dome((Z-.336f)/.221f);
              y-=vtMass*vtPanel*.009f*dome((Z-.726f)/.135f)*ramp((Y-.021f)/.084f);
              x-=side*vtMass*vtNear*vtPanel*(.011f*dome((Z-.68f)/.34f)+.019f*dome((Z-.811f)/.242f)+.009f*dome((Z-.966f)/.136f));
             }
            }
            // Rear quarter of the pelvis. The belt and the seat fold are different
            // landmarks. Carry the lower arc into the hamstring instead of ending it
            // at the leg split. No change to the front, waist, side seam or bones.
            if(feminine>0 && form>0 && fabric<-.5f && Z>.635f && Z<1.106f && Y>.023f){
             float spKnit=fabric< -1.5f ? 1 : 0;
             float spStrength=form*(.58f+.42f*ramp((q.seatSize+.14f)/.36f))*(.63f+.37f*ramp((q.projection+.25f)/.44f));
             float spSupport=spStrength*(1+.10f*thin-.10f*fuller);
             float spApex=.938f+.006f*q.projection;
             float spHeight=(Z-spApex)/(Z>spApex ? 1.106f-spApex : spApex-.735f);
             float spArc=dome(spHeight);
             float spLeg=dome((Z-.776f)/.141f);
             float spRear=ramp((Y-.023f)/.117f)*(1-ramp((a-.165f)/.105f));
             float spPair=dome((a-.086f)/.111f);
             float spReturn=dome((Z-.870f)/.093f);
             float spShape=spArc*(.041f+.021f*spPair)+.011f*spLeg+.012f*spReturn;
             float spDrape=.38f+.62f*spKnit;
             y+=spDrape*spSupport*spRear*spShape;
            }
        
            return new Vector3(x,y,z);
        }
        // Coordinates in the rotating frame of the wrist, in millimetres. Preserve the common sleeve ring.
        static Vector3 handPoint(float x,float y,float z,Build q){
            if(q.figure==1){
             // Height scales the hand independently of the forearm. Match both sides of the seam at -15 mm.
             float stature=1+.0032f*(q.height-172);
             float palmBlend=ramp((z+15)/53);
             float proximal=1-ramp((z+68)/53);
             float bodyScale=.067f*q.size+.042f*q.handSize+.103f*q.wrists+.050f*q.forearms+.038f*q.skeleton+.045f*q.muscle;
             float wristScale=stature*(.873f+bodyScale+proximal*(.025f+.062f*Mathf.Max(0,q.size)+.047f*q.muscle));
             float palmScale=stature*(.957f+.122f*q.handSize+.115f*q.palmWidth);
             float thickness=stature*(.96f+.122f*q.handSize+.043f*q.palmWidth);
             x*=wristScale+(palmScale-wristScale)*palmBlend;
             y*=wristScale+(thickness-wristScale)*palmBlend;
             z+=(stature*(.963f+.14f*q.handSize)-1)*Mathf.Max(0,z)+stature*.115f*q.fingers*Mathf.Max(0,z-79);
             return new Vector3(x,y,z);
            }
            float beyond=ramp((z+15)/75);
            float wrist=(.13f*q.wrists+.03f*q.skeleton+.032f*q.forearms)*(1-beyond);
            float grip=q.figure==2?ramp(q.muscle/.94f):0;
            float mass=.094f*q.handSize+grip*(.046f+.129f*(1-beyond));
            float breadth=(.083f*q.palmWidth+.042f*grip)*beyond;
            float f=Mathf.Max(0,z-79);
            float cuff=grip*(1-ramp((z+68)/53));
            x*=1+mass+wrist+breadth+.115f*cuff;
            y*=1+mass+wrist+.36f*breadth+.153f*cuff;
            z+=mass*z*ramp((z-5)/21)+.085f*q.fingers*f+.051f*grip*z*ramp((z-7)/47);
            return new Vector3(x,y,z);
        }

        // ---- the dials as the page shows them, and the ready bodies (Bodies/Controls.json of Creator_v22) ------------------------------------------
        public static readonly (string name, int dial, bool up)[][] DialGroups =
        {
            new[] { ("MUSCLE MASS", 0, false), ("BODY FAT", 1, false), ("BONES", 2, false), ("CONTOUR", 3, true) },   // Build
            new[] { ("HEAD SIZE", 4, false), ("NECK LENGTH", 5, false), ("NECK WIDTH", 6, false) },   // Head & neck
            new[] { ("SHOULDERS", 7, false), ("SLOPE", 8, false), ("RIBS, WIDTH", 9, false), ("RIBS, DEPTH", 10, false), ("CHEST SIZE", 11, true), ("CHEST HEIGHT", 12, false) },   // Upper body
            new[] { ("ARM LENGTH", 13, false), ("BICEPS", 14, false), ("FOREARMS", 15, false), ("WRISTS", 16, false) },   // Arms
            new[] { ("TORSO", 17, false), ("WAIST", 18, false), ("STOMACH", 19, false) },   // Midsection
            new[] { ("HIPS", 20, false), ("SEAT SIZE", 21, false), ("SEAT DEPTH", 22, false), ("THIGHS", 23, false), ("CALVES", 24, false), ("LEG LENGTH", 25, false), ("INSEAM", 26, false), ("THIGH / SHIN", 27, false) },   // Hips & legs
            new[] { ("HAND SIZE", 28, false), ("PALM WIDTH", 29, false), ("FINGER LENGTH", 30, false) },   // Hands
            new[] { ("FOOT LENGTH", 31, false), ("FOOT WIDTH", 32, false), ("ANKLES", 33, false) },   // Feet
            new[] { ("ROLLED IN", 34, false), ("SLOUCH", 35, false), ("STANCE WIDTH", 36, false) },   // Posture
        };
        public static readonly string[] DialNames = { "BUILD", "HEAD AND NECK", "UPPER BODY", "ARMS", "MIDSECTION", "HIPS AND LEGS", "HANDS", "FEET", "POSTURE" };
        /// <summary>What a figure starts from: 0 as in PC153, 1 a woman's, 2 a man's.</summary>
        static readonly (int frame, int[] dials)[] figures =
        {
            (0, new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
            (1, new[] { 0, 0, 0, 100, 52, -26, -27, -21, 8, 0, -13, 75, 11, 0, -11, -10, -20, 0, -41, 0, 32, 23, 22, 12, 6, 20, 0, 0, -46, -28, -18, -12, -15, 0, 10, 0, -41 }),
            (0, new[] { 0, 0, 0, 0, 17, -11, 4, 17, 2, 16, 4, 0, 0, 0, -7, -6, 0, 0, -26, 0, -17, 4, 9, 7, 6, 12, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, -12 }),
        };
        public static readonly (string name, int figure, int frame, int[] dials)[] Silhouettes =
        {
            ("WILLOW", 1, 1, new[] { 0, 0, -12, 100, 66, -12, -38, -44, 11, -43, -30, 25, 7, 0, -21, -17, -20, 0, -65, -9, 0, -10, 6, -23, -13, 31, 0, 0, -52, -28, -18, -12, -15, 0, 10, 0, -52 }),
            ("STRAIGHT", 1, 1, new[] { 0, 0, 0, 100, 18, -19, -27, 1, -12, 7, -12, 42, -7, -3, -15, -10, -20, 9, 11, 0, -33, -20, 1, -28, -14, 26, 0, 0, -46, -28, -18, -12, -15, 0, 10, 0, 14 }),
            ("HOURGLASS", 1, 1, new[] { 0, 0, 0, 100, 52, -26, -27, -21, 8, 0, -13, 75, 11, 0, -11, -10, -20, 0, -41, 0, 32, 23, 22, 12, 6, 20, 0, 0, -46, -28, -18, -12, -15, 0, 10, 0, -41 }),
            ("BALANCED", 1, 1, new[] { 0, 14, 0, 100, 6, -16, -27, 31, 8, 21, 10, 64, -17, 6, 17, 7, -10, 0, 34, 19, 26, 25, 22, 35, 21, 7, 0, 0, -34, -28, -18, -12, -15, 0, 10, 0, -61 }),
            ("PEAR", 1, 1, new[] { 0, 0, 0, 100, 31, 1, -27, -27, 9, -18, -5, 54, 14, 0, -12, -10, -20, 0, -40, 0, 76, 64, 38, 68, 29, 14, -12, 0, -46, -28, -18, -12, -15, 0, 10, 0, -9 }),
            ("ATHLETIC", 1, 1, new[] { 77, -13, 0, 100, 22, -15, -5, 23, 7, 8, 4, 50, 14, 0, 35, 13, -2, 0, -5, -12, 0, 20, 16, 21, 19, 19, 0, 0, -30, -28, -18, -12, -15, 0, 1, 0, -44 }),
            ("POWERFUL", 2, 0, new[] { 93, -16, 0, 0, -8, -21, 56, 62, 5, 39, 49, 0, 0, 12, 52, 18, 13, 0, -45, -19, -9, 4, 9, 49, 34, 16, 0, 0, 26, 30, 0, 0, 18, 0, 12, 0, 10 }),
            ("LONG LEGS", 1, 1, new[] { 0, 0, 0, 100, 16, 7, -30, -32, 2, -16, -16, 75, 18, -5, -16, -17, -20, -38, -52, -7, 24, 22, 19, 24, 13, 64, 16, -29, -52, -28, -18, -43, -24, -18, 0, 0, -21 }),
        };
        /// <summary>The body begins anew from this figure; height, weight and everything he wears stay.</summary>
        public static void Figure(Look l, int figure) { l.figure = Mathf.Clamp(figure, 0, 2); l.bustSupport = 0; var f = figures[l.figure]; if (l.figure > 0) l.frame = f.frame; for (int k = 0; k < Dials; k++) l.Dial(k, f.dials[k]); }
        public static void Shaped(Look l, int k) { var s = Silhouettes[k]; l.figure = s.figure; l.frame = s.frame; for (int i = 0; i < Dials; i++) l.Dial(i, s.dials[i]); }
        /// <summary>The silhouette he has now; -1: his own.</summary>
        public static int Silhouette(Look l) { for (int s = 0; s < Silhouettes.Length; s++) { var q = Silhouettes[s]; bool all = q.figure == l.figure && q.frame == l.frame; for (int k = 0; k < Dials && all; k++) all = l.Dial(k) == q.dials[k]; if (all) return s; } return -1; }

        /// <summary>A point of the bind pose on this body (the studio's Position): metres, the game's axes.</summary>
        static Vector3 Place(Vector3 p, float[] grow, int g, Look l, Build q, bool head, float fabric)
        {
            float x = p.x, y = p.y; if (l.frame != 0) { int j = g + (l.frame - 1) * 2; x += grow[j]; y += grow[j + 1]; }
            float weight = (l.weight < 0 ? l.weight * 0.67f : l.weight) * 0.01f * (q.figure > 0 ? 0.25f : 1f); x += weight * grow[g + 4]; y += weight * grow[g + 5];
            float wide = Wide(l), scale = Mathf.SmoothStep(0.875f * Mathf.Pow(l.height / 175f, 0.4f), wide, (p.z - 0.165f) / 0.24f); var to = bodyPoint(x, y, p.z, p.x, p.y, p.z, q, head, fabric);
            return new Vector3(-to.x * scale, High(p.z, wide, l) + (to.z - p.z) * wide, -to.y * scale);
        }
        static float Wide(Look l) => 0.875f * Mathf.Pow(l.height / 175f, 0.70f);
        static float High(float z, float wide, Look l) { float h = l.height * 0.01f; return z >= 1.64f ? h + (z - 2f) * wide : z * (h - 0.36f * wide) / 1.64f; }

        /// <summary>A point of a hand, given in millimetres from its wrist.</summary>
        static Vector3 Metric(Vector3[] rest, int h, Vector3 mm, Build q)
        {
            var axis = (rest[h] - rest[h - 1]).normalized; float side = h == Limbs.HandL ? -1f : 1f; var normal = side * Vector3.Cross(axis, Vector3.forward).normalized; var across = side * Vector3.Cross(normal, axis);
            var at = handPoint(mm.x, mm.y, mm.z, q); return rest[h] + 0.001f * (at.x * across + at.y * normal + at.z * axis);
        }

        /// <summary>The studio's light over a changed body: where its dials push the cloth out, the corners' normals follow the new faces.</summary>
        static void Relight(Piece p, Build q, Vector3[] v, Vector3[] n, int at)
        {
            if (p.weld == null || !(q.contour != 0 || q.bust != 0 || q.figure == 2 && q.muscle > 0 || q.figure > 0 && p.fabric > 0.865f)) return; var field = new Vector3[p.corners];
            for (int t = 0; t < p.solid; t += 3) { int a = p.idx[t], b = p.idx[t + 1], c = p.idx[t + 2]; var plane = Vector3.Cross(v[at + b] - v[at + a], v[at + c] - v[at + a]); field[p.weld[a]] += plane; field[p.weld[b]] += plane; field[p.weld[c]] += plane; }
            float mix = Mathf.Min(1f, Mathf.Max(Mathf.Max(q.contour, 1.6f * Mathf.Abs(q.bust)), q.figure == 2 ? q.muscle : 0f));
            for (int j = 0; j < p.corners; j++)
            {
                var unit = field[p.weld[j]]; if (unit.sqrMagnitude < 1e-18f) continue; unit /= unit.magnitude; var old = n[at + j]; bool back = j >= p.front; if (back) old = -old; if (Vector3.Dot(unit, old) < 0f) unit = -unit;
                float distance = Mathf.Abs(p.v[j].x), elevation = p.v[j].z;
                float deltoid = q.figure > 0 && p.fabric > 0.865f ? 0.84f * ramp((distance - 0.060f) / 0.077f) * (1 - ramp((distance - 0.309f) / 0.068f)) * ramp((elevation - 1.365f) / 0.106f) : 0f;
                float gain = Mathf.Max(deltoid, mix * (1 - ramp((distance - 0.164f) / 0.081f)) * ramp((elevation - 0.57f) / 0.18f) * (1 - ramp((elevation - 1.523f) / 0.10f))); var to = Vector3.Lerp(old, unit, gain).normalized;
                if (deltoid > 0f)
                {
                    float yoke = 0.83f * ramp((distance - 0.063f) / 0.033f) * ramp((elevation - 1.595f) / 0.048f), t = Mathf.Max(yoke, 0.86f * ramp((distance - 0.132f) / 0.059f)) * (1 - ramp((distance - 0.261f) / 0.072f)) * ramp((elevation - 1.396f) / 0.091f);
                    var cap = new Vector3(-Mathf.Sign(p.v[j].x) * Mathf.Max(0.025f, (distance - 0.168f) / 0.120f), (elevation - 1.497f) / 0.124f, -(p.v[j].y - 0.032f) / 0.066f); to = Vector3.Lerp(to, cap.normalized, t).normalized;
                }
                n[at + j] = back ? -to : to;
            }
        }
    }
}
