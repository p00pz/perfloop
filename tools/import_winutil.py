"""Imports the registry/service-only tweaks from upstream WinUtil (MIT) into PerfLoop's catalog.
Script-based tweaks are intentionally NOT imported (they cannot be journaled/reverted safely).
Usage: python import_winutil.py <winutil/config/tweaks.json> <out.json>"""
import json, sys
src, out = sys.argv[1], sys.argv[2]
t = json.load(open(src, encoding='utf-8'), strict=False)

# winutil id -> (our id, plain Arabic name, risk, min profile, tags, invert-toggle)
PICK = {
 'WPFToggleGameMode':          ('win.gamemode',   'وضع الألعاب في ويندوز',                          'low',    'safe',    ['gaming'], False),
 'WPFToggleMouseAcceleration': ('win.mouseaccel',  'تثبيت حركة الماوس (بدون تسارع)',                 'low',    'gaming',  ['gaming','input'], True),
 'WPFTweaksDisableBGapps':     ('win.bgapps',      'منع تطبيقات ويندوز من الشغل بالخلفية',           'low',    'safe',    ['ram','background'], False),
 'WPFTweaksActivity':          ('win.activity',    'إيقاف تسجيل نشاطك في ويندوز',                    'low',    'safe',    ['background','privacy'], False),
 'WPFTweaksConsumerFeatures':  ('win.consumer',    'منع التطبيقات الإعلانية المقترحة',               'low',    'safe',    ['background','privacy'], False),
 'WPFTweaksDeliveryOptimization': ('win.deliveryopt','منع ويندوز من رفع التحديثات بإنترنتك لغيرك',    'low',    'safe',    ['network','background'], False),
 'WPFTweaksServices':          ('win.services',    'إيقاف خدمات ويندوز اللي ما تحتاجها',              'medium', 'extreme', ['ram','boot','background'], False),
 'WPFTweaksTelemetry':         ('win.telemetry',   'إيقاف إرسال بيانات جهازك لمايكروسوفت',           'medium', 'extreme', ['background','privacy'], False),
 'WPFTweaksLocation':          ('win.location',    'إيقاف تحديد الموقع',                              'low',    'safe',    ['background','privacy'], False),
 'WPFTweaksEndTaskOnTaskbar':  ('win.endtask',     'زر «إنهاء المهمة» عند النقر يمين على شريط المهام', 'low',   'safe',    ['gaming'], False),
 'WPFTweaksPreventDeviceMetadataFromNetwork': ('win.devmeta','منع تنزيل برامج الأجهزة تلقائياً',    'low',    'safe',    ['background','privacy'], False),
 'WPFTweaksWPBT':              ('win.wpbt',        'منع تشغيل برامج الشركة المصنّعة المخفية عند الإقلاع', 'low', 'gaming', ['privacy'], False),
 'WPFMultiplaneOverlay':       ('win.mpo',         'علاج وميض أو تقطيع الصورة (MPO)',                 'low',    'extreme', ['gpu'], False),
 'WPFTweaksDisableSearchIndexing': ('win.searchindex','إيقاف فهرسة الملفات للبحث',                    'medium', 'extreme', ['boot','disk','background'], False),
}
AR_DESC = {
 'win.gamemode':    'ويندوز يعطي لعبتك الأولوية ويهدّي البرامج الثانية وقت اللعب.',
 'win.mouseaccel':  'الماوس يتحرك نفس المسافة دائماً مهما كانت سرعة يدك — تصويب أدق في ألعاب الـFPS. يتطبق فوراً.',
 'win.bgapps':      'تطبيقات المتجر تتوقف عن الشغل وأنت ما تستخدمها، فتتحرر ذاكرة ومعالج للعبة.',
 'win.activity':    'ويندوز يوقف تسجيل البرامج والملفات اللي فتحتها — يخفف شغل الخلفية.',
 'win.consumer':    'ويندوز ما ينزّل لحاله تطبيقات وألعاب إعلانية مقترحة.',
 'win.deliveryopt': 'ويندوز ما يستخدم إنترنتك لرفع التحديثات لأجهزة ثانية — نطاق أكثر لك وقت اللعب أونلاين.',
 'win.services':    'خدمات في ويندوز (مثل الخرائط والتحليلات) تشتغل فقط عند الحاجة بدل ما تشتغل طول الوقت.',
 'win.telemetry':   'ويندوز يوقف إرسال معلومات استخدام جهازك لمايكروسوفت وخدماتها الخلفية.',
 'win.location':    'يوقف خدمة تحديد الموقع اللي تشتغل بالخلفية. ما تحتاجها للألعاب.',
 'win.endtask':     'تضغط يمين على أي برنامج معلّق في شريط المهام وتنهيه مباشرة — مفيد إذا علّقت لعبتك.',
 'win.devmeta':     'ويندوز ما ينزّل لحاله برامج وصور للأجهزة اللي توصلها (ماوس، كيبورد…).',
 'win.wpbt':        'يمنع الشركة المصنّعة للوحة الأم من تشغيل برامجها تلقائياً مع كل إقلاع بدون ما تعرف.',
 'win.mpo':         'يعالج مشاكل الوميض الأسود أو تقطّع الصورة اللي تظهر عند بعض مستخدمي كروت NVIDIA وAMD. لا تفعّله إذا ما عندك مشكلة.',
 'win.searchindex': 'يوقف ويندوز عن فهرسة ملفاتك بالخلفية. يخفف نشاط القرص. البحث في ويندوز يصير أبطأ شوي.',
}
# id -> (impact, honest sentence). Wording follows what independent tests/Microsoft docs support.
EVIDENCE = {
 'win.gamemode':    ('Situational', 'اختبارات مستقلة: فرق صغير جداً في متوسط الفريمات، وقد يثبّت أسوأ اللحظات إذا برامج الخلفية تزاحم لعبتك. جرّبه وقِس.'),
 'win.mouseaccel':  ('Quality', 'ما يغيّر عدد الفريمات. يعطيك تصويباً ثابتاً ومتوقعاً.'),
 'win.bgapps':      ('Small', 'يوفّر قدراً صغيراً من الذاكرة. ما نتوقع فرقاً واضحاً في الفريمات إذا رامك كافية.'),
 'win.activity':    ('Small', 'فائدته للخصوصية ونظافة الخلفية أكثر من الأداء.'),
 'win.consumer':    ('Small', 'نظافة للنظام أكثر من الأداء.'),
 'win.deliveryopt': ('Small', 'يوفّر نطاق الإنترنت. يفيد اللعب أونلاين على اتصال محدود أو أثناء تحديثات كبيرة.'),
 'win.services':    ('Small', 'الفائدة الأوضح في سرعة الإقلاع وتخفيف الذاكرة؛ أثره على الفريمات صغير غالباً.'),
 'win.telemetry':   ('Small', 'يخفف نشاط الخلفية والإرسال. فائدته للخصوصية أكثر من الفريمات.'),
 'win.location':    ('Small', 'يخفف خدمة خلفية وخصوصية أكثر. ما يأثر على الفريمات.'),
 'win.endtask':     ('Quality', 'ميزة راحة: تقفل البرنامج المعلّق بنقرتين بدون فتح مدير المهام.'),
 'win.devmeta':     ('Small', 'يمنع تنزيلات خلفية عند توصيل الأجهزة. أثره على الأداء صغير.'),
 'win.wpbt':        ('Small', 'للأمان والخصوصية. لا يؤثر على الفريمات.'),
 'win.mpo':         ('Situational', 'يحل مشكلة معروفة عند بعض الأجهزة فقط (وميض/تقطيع الشاشة). على الأجهزة السليمة لا فائدة منه.'),
 'win.searchindex': ('Situational', 'الفائدة أوضح على الهارد (HDD). على SSD الأثر صغير. تكلفته: بحث أبطأ في قائمة ابدأ.'),
}
TYPES = {'DWord','String','QWord','ExpandString','Binary'}
cat = []
for wid, (oid, name, risk, prof, tags, invert) in PICK.items():
    w = t[wid]
    regs = []
    for r in w.get('registry', []):
        if 'Values' in r:   # combo-box tweak (MPO): take the less aggressive 'Disabled (Compatibility)' choice
            v = r['Values']['Disabled (Compatibility)']
            regs.append({'path': r['Path'], 'name': r['Name'], 'type': r['Type'], 'value': v}); continue
        v = r['OriginalValue'] if invert else r['Value']
        if r['Name'] == 'EnableActivityFeed': v = '0'   # 0 = Activity Feed off (the upstream value kept it on)
        assert r['Type'] in TYPES, (wid, r['Type'])
        regs.append({'path': r['Path'], 'name': r['Name'], 'type': r['Type'], 'value': v})
    # SharedAccess (Internet Connection Sharing) is skipped: disabling it breaks Windows Mobile Hotspot
    svcs = [{'name': s['Name'], 'startup': s['StartupType']} for s in w.get('service', []) if s['Name'] != 'SharedAccess']
    cat.append({'id': oid, 'source': 'winutil:' + wid, 'name': name, 'description': AR_DESC[oid], 'upstreamDescription': w.get('Description', ''),
                'risk': risk, 'minProfile': prof, 'impact': EVIDENCE[oid][0], 'evidence': EVIDENCE[oid][1], 'tags': tags, 'registry': regs, 'services': svcs,
                'note': 'script parts of the upstream tweak are not imported' if 'InvokeScript' in w else ''})
json.dump(cat, open(out, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print('imported', len(cat), 'tweaks,', sum(len(c['registry']) for c in cat), 'registry ops,', sum(len(c['services']) for c in cat), 'service ops')
