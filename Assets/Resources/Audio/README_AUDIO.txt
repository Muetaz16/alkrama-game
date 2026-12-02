# مجلد الصوتيات الجاهز للاستبدال الفوري — الكرامة (HDRP)

أي ملف صوتي (.wav أو .ogg) تضعه هنا يتم تحميله تلقائياً فوق الصوت البرمجي دون تعديل أي سطر كود:

## 1. أصوات الأسلحة والقتال (مؤقتة من مصادر CC0 ثم تسجيلات استوديو)
المسار: Assets/Resources/Audio/SFX/
- AkP.wav          -> طلقة بندقية AK-47 للّاعب (قريبة وقوية)
- SnP.wav          -> طلقة قناصة VSS
- AkE.wav          -> طلقات الأعداء والرفاق
- Explosion.wav    -> انفجار قنبلة / فلاش بانغ
- MagOut.wav       -> نزع المخزن
- MagIn.wav        -> تركيب المخزن
- BoltBack.wav     -> سحب الترباس
- BoltFwd.wav      -> إفلات الترباس
- radio_beep.wav   -> نغمة فتح اللاسلكي العسكري
- radio_static.wav -> وشوشة اللاسلكي

مصادر CC0 مجانية موصى بها مؤقتاً (ترخيص Public Domain بدون قيود تجارية):
- Freesound.org (فلتر Creative Commons 0): حزم "AK47 SFX" و "Walkie Talkie Beep" و "Walkie_Talkie_Static"
- OpenGameArt.org (قسم Audio -> CC0): حزم "Military Gunshot / Rifle / Explosion"
- Pixabay / Mixkit (مؤثرات صوتية مجانية للاستخدام التجاري)

## 2. أصوات الأبطال والنداءات البرقاوية (معالجة تلقائياً بفلتر راديو عسكري)
المسار: Assets/Resources/Audio/Radio/
- أي ملف .wav تسجله بصوت برقاوي وتضعه هنا يمر تلقائياً عبر فلتر راديو عسكري (420–2850 Hz + تشويش خفيف) في RadioAudio.cs.
