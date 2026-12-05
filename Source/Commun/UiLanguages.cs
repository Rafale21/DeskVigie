using System;
using System.Collections.Generic;

internal static class UiLanguages
{
    public static readonly string[] Labels={"Automatique","Français","English","tlhIngan Hol",
        "简体中文","हिन्दी","Español","العربية","বাংলা","Português","Русский","اردو"};
    private static readonly string[] Codes={"","fr","en","tlh","zh","hi","es","ar","bn","pt","ru","ur"};
    private static readonly Dictionary<string,string[]> Entries=Build();

    public static int Match(string cultureName)
    {
        int found=Array.IndexOf(Codes,cultureName.Split('-')[0].ToLowerInvariant());
        return found>0?found:2;
    }

    public static string CultureName(int language)
    {
        return Codes[language];
    }

    public static string Text(int language,string english)
    {
        string[] fields;
        if(!Entries.TryGetValue(english,out fields))return english;
        string value=fields[language-4];
        return value.Length==0?english:value;
    }

    private static Dictionary<string,string[]> Build()
    {
        var result=new Dictionary<string,string[]>(StringComparer.Ordinal);
        string data=@"Quit|退出|बंद करें|Salir|خروج|প্রস্থান|Sair|Выход|بند کریں
Volume unavailable|卷不可用|वॉल्यूम उपलब्ध नहीं|Volumen no disponible|وحدة التخزين غير متاحة|ভলিউম অনুপলব্ধ|Volume indisponível|Том недоступен|والیوم دستیاب نہیں
Add a widget|添加小组件|विजेट जोड़ें|Añadir un widget|إضافة أداة|উইজেট যোগ করুন|Adicionar widget|Добавить виджет|ویجٹ شامل کریں
All widgets on top|所有小组件置顶|सभी विजेट ऊपर|Todos los widgets siempre visibles|جميع الأدوات في المقدمة|সব উইজেট উপরে|Todos os widgets no topo|Все виджеты поверх окон|تمام ویجٹس اوپر
Network|网络|नेटवर्क|Red|الشبكة|নেটওয়ার্ক|Rede|Сеть|نیٹ ورک
Disks|磁盘|डिस्क|Discos|الأقراص|ডিস্ক|Discos|Диски|ڈسک
Power|功率|बिजली|Potencia|القدرة|বিদ্যুৎ|Potência|Мощность|بجلی
Clock|时钟|घड़ी|Reloj|الساعة|ঘড়ি|Relógio|Часы|گھڑی
Image|图像|चित्र|Imagen|صورة|ছবি|Imagem|Изображение|تصویر
Save settings…|保存设置…|सेटिंग्स सहेजें…|Guardar ajustes…|حفظ الإعدادات…|সেটিংস সংরক্ষণ করুন…|Salvar configurações…|Сохранить настройки…|ترتیبات محفوظ کریں…
Load settings…|加载设置…|सेटिंग्स लोड करें…|Cargar ajustes…|تحميل الإعدادات…|সেটিংস লোড করুন…|Carregar configurações…|Загрузить настройки…|ترتیبات لوڈ کریں…
DeskVigie backup|DeskVigie 备份|DeskVigie बैकअप|Copia de DeskVigie|نسخة DeskVigie|DeskVigie ব্যাকআপ|Backup do DeskVigie|Резервная копия DeskVigie|DeskVigie بیک اپ
Invalid settings backup.|设置备份无效。|सेटिंग्स का बैकअप अमान्य है।|La copia de ajustes no es válida.|النسخة الاحتياطية للإعدادات غير صالحة.|সেটিংস ব্যাকআপটি সঠিক নয়।|Backup de configurações inválido.|Недопустимая резервная копия настроек.|ترتیبات کا بیک اپ درست نہیں۔
Close the widgets before loading.|加载前请关闭小组件。|लोड करने से पहले विजेट बंद करें।|Cierra los widgets antes de cargar.|أغلق الأدوات قبل التحميل.|লোড করার আগে উইজেট বন্ধ করুন।|Feche os widgets antes de carregar.|Закройте виджеты перед загрузкой.|لوڈ کرنے سے پہلے ویجٹس بند کریں۔
load_settings_warning|用备份替换当前设置并重新打开保存的小组件吗？|मौजूदा सेटिंग्स इस बैकअप से बदलें और सहेजे गए विजेट फिर खोलें?|¿Reemplazar los ajustes actuales por esta copia y volver a abrir los widgets guardados?|هل تريد استبدال الإعدادات الحالية بهذه النسخة وإعادة فتح الأدوات المحفوظة؟|বর্তমান সেটিংস ব্যাকআপ দিয়ে বদলে সংরক্ষিত উইজেটগুলো আবার খুলবেন?|Substituir as configurações atuais por este backup e reabrir os widgets salvos?|Заменить текущие настройки резервной копией и открыть сохранённые виджеты?|موجودہ ترتیبات کو بیک اپ سے بدلیں اور محفوظ ویجٹس دوبارہ کھولیں؟
Help|帮助|सहायता|Ayuda|مساعدة|সহায়তা|Ajuda|Справка|مدد
Widget guide|小组件指南|विजेट गाइड|Guía de widgets|دليل الأدوات|উইজেট নির্দেশিকা|Guia dos widgets|Руководство по виджетам|ویجٹ گائیڈ
Donate|捐赠|दान करें|Donar|تبرّع|দান করুন|Fazer uma doação|Поддержать проект|عطیہ دیں
Images and refresh|图像与刷新|चित्र और रीफ़्रेश|Imágenes y actualización|الصور والتحديث|ছবি ও আপডেট|Imagens e atualização|Изображения и обновление|تصاویر اور تازہ کاری
Recovery and settings|恢复与设置|पुनर्प्राप्ति और सेटिंग्स|Recuperación y ajustes|الاستعادة والإعدادات|পুনরুদ্ধার ও সেটিংস|Recuperação e configurações|Восстановление и настройки|بحالی اور ترتیبات
Close|关闭|बंद करें|Cerrar|إغلاق|বন্ধ করুন|Fechar|Закрыть|بند کریں
Reset all settings…|重置所有设置…|सभी सेटिंग्स रीसेट करें…|Restablecer todos los ajustes…|إعادة ضبط كل الإعدادات…|সব সেটিংস রিসেট করুন…|Redefinir todas as configurações…|Сбросить все настройки…|تمام ترتیبات ری سیٹ کریں…
reset_all_warning|永久删除所有小组件的设置（包括位置、图像链接和启动配置）吗？删除后 DeskVigie 将退出。|सभी विजेट की सेटिंग्स, स्थान, चित्र लिंक और स्टार्टअप सेटिंग्स स्थायी रूप से मिटाएँ? इसके बाद DeskVigie बंद हो जाएगा।|¿Eliminar permanentemente todos los ajustes, posiciones, enlaces de imágenes y configuración de inicio? DeskVigie se cerrará al terminar.|هل تريد حذف جميع الإعدادات والمواقع وروابط الصور وإعدادات بدء التشغيل نهائيًا؟ سيُغلق DeskVigie بعد الحذف.|সব সেটিংস, অবস্থান, ছবির লিংক ও স্টার্টআপ সেটিংস স্থায়ীভাবে মুছবেন? মুছে ফেলার পরে DeskVigie বন্ধ হবে।|Apagar permanentemente todas as configurações, posições, links de imagens e opções de inicialização? O DeskVigie será fechado ao terminar.|Удалить все настройки, позиции, ссылки на изображения и параметры автозапуска? После удаления DeskVigie закроется.|تمام ترتیبات، جگہیں، تصویری لنکس اور آغاز کی ترتیبات مستقل حذف کریں؟ حذف ہونے پر DeskVigie بند ہو جائے گا۔
Size 1|大小 1|आकार 1|Tamaño 1|الحجم 1|আকার ১|Tamanho 1|Размер 1|سائز 1
Size 2|大小 2|आकार 2|Tamaño 2|الحجم 2|আকার ২|Tamanho 2|Размер 2|سائز 2
Open widgets|已打开的小组件|खुले विजेट|Widgets abiertos|الأدوات المفتوحة|খোলা উইজেট|Widgets abertos|Открытые виджеты|کھلے ویجٹس
No open widgets|没有打开的小组件|कोई विजेट खुला नहीं है|No hay widgets abiertos|لا توجد أدوات مفتوحة|কোনো উইজেট খোলা নেই|Nenhum widget aberto|Нет открытых виджетов|کوئی ویجٹ کھلا نہیں
Hidden|已隐藏|छिपा हुआ|Oculto|مخفي|লুকানো|Oculto|Скрыт|پوشیدہ
Off-screen|屏幕外|स्क्रीन के बाहर|Fuera de pantalla|خارج الشاشة|পর্দার বাইরে|Fora da tela|Вне экрана|اسکرین سے باہر
Flash (2 s)|闪烁（2 秒）|चमकाएँ (2 सेकंड)|Parpadear (2 s)|وميض (ثانيتان)|ঝলক (২ সেকেন্ড)|Piscar (2 s)|Подсветить (2 с)|چمکائیں (2 سیکنڈ)
Bring to primary display|移到主屏幕|मुख्य स्क्रीन पर लाएँ|Traer a la pantalla principal|النقل إلى الشاشة الرئيسية|প্রধান পর্দায় আনুন|Mover para a tela principal|Перенести на главный экран|مرکزی اسکرین پر لائیں
Reset position|重置位置|स्थान रीसेट करें|Restablecer posición|إعادة تعيين الموضع|অবস্থান রিসেট করুন|Redefinir posição|Сбросить положение|جگہ ری سیٹ کریں
Reset settings…|重置设置…|सेटिंग्स रीसेट करें…|Restablecer ajustes…|إعادة ضبط الإعدادات…|সেটিংস রিসেট করুন…|Redefinir configurações…|Сбросить настройки…|ترتیبات ری سیٹ کریں…
Restore this widget’s default settings?|恢复此小组件的默认设置？|इस विजेट की डिफ़ॉल्ट सेटिंग्स लौटाएँ?|¿Restablecer los ajustes predeterminados de este widget?|هل تريد استعادة الإعدادات الافتراضية لهذه الأداة؟|এই উইজেটের ডিফল্ট সেটিংস ফেরাবেন?|Restaurar as configurações padrão deste widget?|Восстановить настройки виджета по умолчанию?|اس ویجٹ کی طے شدہ ترتیبات بحال کریں؟
IMAGE|图像|चित्र|IMAGEN|صورة|ছবি|IMAGEM|ИЗОБРАЖЕНИЕ|تصویر
Set the image URL|设置图像链接|चित्र का लिंक सेट करें|Configurar enlace de imagen|تعيين رابط الصورة|ছবির লিংক সেট করুন|Configurar link da imagem|Задать ссылку на изображение|تصویر کا لنک مقرر کریں
Direct image URL…|图像直接链接…|चित्र का सीधा लिंक…|Enlace directo de la imagen…|رابط الصورة المباشر…|ছবির সরাসরি লিংক…|Link direto da imagem…|Прямая ссылка на изображение…|تصویر کا براہ راست لنک…
Original size|原始大小|मूल आकार|Tamaño original|الحجم الأصلي|আসল আকার|Tamanho original|Исходный размер|اصل سائز
Open widgets folder|打开小组件文件夹|विजेट फ़ोल्डर खोलें|Abrir carpeta de widgets|فتح مجلد الأدوات|উইজেট ফোল্ডার খুলুন|Abrir pasta de widgets|Открыть папку виджетов|ویجٹس کا فولڈر کھولیں
Image width|图像宽度|चित्र की चौड़ाई|Ancho de la imagen|عرض الصورة|ছবির প্রস্থ|Largura da imagem|Ширина изображения|تصویر کی چوڑائی
Refresh image|刷新图像|चित्र रीफ़्रेश करें|Actualizar imagen|تحديث الصورة|ছবি আপডেট করুন|Atualizar imagem|Обновить изображение|تصویر تازہ کریں
Automatic refresh…|自动刷新…|स्वचालित रीफ़्रेश…|Actualización automática…|التحديث التلقائي…|স্বয়ংক্রিয় আপডেট…|Atualização automática…|Автообновление…|خودکار تازہ کاری…
Refreshing image…|正在刷新图像…|चित्र रीफ़्रेश हो रहा है…|Actualizando imagen…|جارٍ تحديث الصورة…|ছবি আপডেট হচ্ছে…|Atualizando imagem…|Обновление изображения…|تصویر تازہ ہو رہی ہے…
Could not refresh the image.|无法刷新图像。|चित्र रीफ़्रेश नहीं हो सका।|No se pudo actualizar la imagen.|تعذّر تحديث الصورة.|ছবি আপডেট করা যায়নি।|Não foi possível atualizar a imagem.|Не удалось обновить изображение.|تصویر تازہ نہیں ہو سکی۔
HTTP or HTTPS address|HTTP 或 HTTPS 地址|HTTP या HTTPS पता|Dirección HTTP o HTTPS|عنوان HTTP أو HTTPS|HTTP বা HTTPS ঠিকানা|Endereço HTTP ou HTTPS|Адрес HTTP или HTTPS|HTTP یا HTTPS پتہ
Enter a valid HTTP or HTTPS URL.|请输入有效的 HTTP 或 HTTPS 链接。|मान्य HTTP या HTTPS लिंक दर्ज करें।|Introduce un enlace HTTP o HTTPS válido.|أدخل رابط HTTP أو HTTPS صالحًا.|বৈধ HTTP বা HTTPS লিংক লিখুন।|Insira um link HTTP ou HTTPS válido.|Введите действительную ссылку HTTP или HTTPS.|درست HTTP یا HTTPS لنک درج کریں۔
At regular intervals|按固定间隔|नियमित अंतराल पर|A intervalos regulares|على فترات منتظمة|নিয়মিত বিরতিতে|Em intervalos regulares|Через равные интервалы|مقررہ وقفوں سے
From a set time|从指定时间开始|तय समय से|A partir de una hora fija|بدءًا من وقت محدد|নির্দিষ্ট সময় থেকে|A partir de um horário fixo|С указанного времени|مقررہ وقت سے
Interval|间隔|अंतराल|Intervalo|الفاصل|বিরতি|Intervalo|Интервал|وقفہ
Seconds|秒|सेकंड|Segundos|ثوانٍ|সেকেন্ড|Segundos|Секунды|سیکنڈ
Minutes|分钟|मिनट|Minutos|دقائق|মিনিট|Minutos|Минуты|منٹ
Hours|小时|घंटे|Horas|ساعات|ঘণ্টা|Horas|Часы|گھنٹے
Cancel|取消|रद्द करें|Cancelar|إلغاء|বাতিল|Cancelar|Отмена|منسوخ کریں
Theme|主题|थीम|Tema|السمة|থিম|Tema|Тема|تھیم
Transparent|透明|पारदर्शी|Transparente|شفاف|স্বচ্ছ|Transparente|Прозрачный|شفاف
Always on top|始终置顶|हमेशा ऊपर|Siempre visible|دائماً في المقدمة|সব সময় উপরে|Sempre no topo|Поверх окон|ہمیشہ اوپر
Snap to edges|贴靠边缘|किनारों से जोड़ें|Ajustar a los bordes|محاذاة الحواف|প্রান্তে আটকান|Ajustar às bordas|Привязка к краям|کناروں سے جوڑیں
Disabled|已禁用|बंद|Desactivado|معطّل|বন্ধ|Desativado|Отключено|غیر فعال
Normal mode|普通模式|सामान्य मोड|Modo normal|الوضع العادي|স্বাভাবিক মোড|Modo normal|Обычный режим|عام وضع
Administrator mode|管理员模式|व्यवस्थापक मोड|Modo administrador|وضع المسؤول|প্রশাসক মোড|Modo administrador|Режим администратора|منتظم وضع
Some widgets could not open.|部分小组件未能打开。|कुछ विजेट नहीं खुल सके।|Algunos widgets no pudieron abrirse.|تعذّر فتح بعض الأدوات.|কিছু উইজেট খুলতে পারেনি।|Não foi possível abrir alguns widgets.|Некоторые виджеты не удалось открыть.|کچھ ویجٹس نہیں کھل سکے۔
Start with Windows|随 Windows 启动|Windows के साथ शुरू करें|Iniciar con Windows|التشغيل مع Windows|Windows-এর সাথে চালু করুন|Iniciar com o Windows|Запускать с Windows|Windows کے ساتھ چلائیں
Sync themes|同步主题|थीम सिंक करें|Sincronizar temas|مزامنة السمات|থিম সিঙ্ক করুন|Sincronizar temas|Синхронизация тем|تھیم ہم آہنگ کریں
Windows accent color|Windows 强调色|Windows का एक्सेंट रंग|Color de énfasis de Windows|لون تمييز Windows|Windows-এর অ্যাকসেন্ট রং|Cor de destaque do Windows|Цвет акцента Windows|Windows کا نمایاں رنگ
Tint dark background|为深色背景着色|गहरे बैकग्राउंड को रंगें|Teñir el fondo oscuro|تلوين الخلفية الداكنة|গাঢ় পটভূমি রাঙান|Colorir fundo escuro|Оттенок тёмного фона|گہرے پس منظر کا رنگ
Language|语言|भाषा|Idioma|اللغة|ভাষা|Idioma|Язык|زبان
Sensor help|传感器帮助|सेंसर सहायता|Ayuda de sensores|مساعدة المستشعرات|সেন্সর সহায়তা|Ajuda dos sensores|Справка по датчикам|سینسر مدد
Automatic|自动|स्वचालित|Automático|تلقائي|স্বয়ংক্রিয়|Automático|Автоматически|خودکار
Orange|橙色|नारंगी|Naranja|برتقالي|কমলা|Laranja|Оранжевый|نارنجی
Blue|蓝色|नीला|Azul|أزرق|নীল|Azul|Синий|نیلا
Green|绿色|हरा|Verde|أخضر|সবুজ|Verde|Зелёный|سبز
Purple|紫色|बैंगनी|Morado|أرجواني|বেগুনি|Roxo|Фиолетовый|جامنی
Red|红色|लाल|Rojo|أحمر|লাল|Vermelho|Красный|سرخ
Black|黑色|काला|Negro|أسود|কালো|Preto|Чёрный|سیاہ
Dark gray|深灰色|गहरा स्लेटी|Gris oscuro|رمادي داكن|গাঢ় ধূসর|Cinza-escuro|Тёмно-серый|گہرا سرمئی
Gray|灰色|स्लेटी|Gris|رمادي|ধূসর|Cinza|Серый|سرمئی
White|白色|सफ़ेद|Blanco|أبيض|সাদা|Branco|Белый|سفید
Show all CPU traces|显示所有 CPU 曲线|सभी CPU रेखाएँ दिखाएँ|Mostrar todas las curvas de CPU|عرض كل منحنيات CPU|সব CPU রেখা দেখান|Mostrar todas as curvas da CPU|Все графики ЦП|تمام CPU منحنیات دکھائیں
Sensor details|传感器详情|सेंसर विवरण|Detalles de sensores|تفاصيل المستشعر|সেন্সরের বিবরণ|Detalhes dos sensores|Данные датчиков|سینسر کی تفصیل
No CPU fan found|未找到 CPU 风扇|CPU पंखा नहीं मिला|No se encontró el ventilador de la CPU|لم تُكتشف مروحة CPU|CPU ফ্যান পাওয়া যায়নি|Ventoinha da CPU não encontrada|Вентилятор ЦП не найден|CPU پنکھا نہیں ملا
No CPU temperature found|未找到 CPU 温度|CPU तापमान नहीं मिला|No se encontró la temperatura de la CPU|لا تتوفر حرارة CPU|CPU তাপমাত্রা পাওয়া যায়নি|Temperatura da CPU não encontrada|Температура ЦП недоступна|CPU کا درجہ حرارت دستیاب نہیں
Network adapter…|网络适配器…|नेटवर्क अडैप्टर…|Adaptador de red…|محول الشبكة…|নেটওয়ার্ক অ্যাডাপ্টার…|Adaptador de rede…|Сетевой адаптер…|نیٹ ورک اڈاپٹر…
Paginate threads|线程分页|थ्रेड पृष्ठों में बाँटें|Dividir los hilos en páginas|تقسيم الخيوط إلى صفحات|থ্রেডগুলো পাতায় ভাগ করুন|Dividir as threads em páginas|Разбить потоки на страницы|تھریڈز کو صفحات میں تقسیم کریں
Show thread rows|显示线程行|थ्रेड की पंक्तियाँ दिखाएँ|Mostrar filas de hilos|إظهار صفوف الخيوط|থ্রেডের সারি দেখান|Mostrar linhas das threads|Показать строки потоков|تھریڈ کی قطاریں دکھائیں
Show chart|显示图表|ग्राफ़ दिखाएँ|Mostrar gráfico|إظهار الرسم البياني|গ্রাফ দেখান|Mostrar gráfico|Показать график|گراف دکھائیں
Device absent|设备不存在|उपकरण अनुपलब्ध|Dispositivo ausente|الجهاز غير موجود|ডিভাইস নেই|Dispositivo ausente|Нет устройства|آلہ موجود نہیں
Chart duration…|图表时长…|ग्राफ़ की अवधि…|Duración del gráfico…|مدة الرسم البياني…|গ্রাফের সময়সীমা…|Duração do gráfico…|Длительность графика…|گراف کا دورانیہ…
Receive (DL)|接收 (DL)|डाउनलोड (DL)|Descarga (DL)|استقبال (DL)|ডাউনলোড (DL)|Recepção (DL)|Приём (DL)|ڈاؤن لوڈ (DL)
Send (UP)|发送 (UP)|अपलोड (UP)|Subida (UP)|إرسال (UP)|আপলোড (UP)|Envio (UP)|Отправка (UP)|اپ لوڈ (UP)
All adapters|所有适配器|सभी अडैप्टर|Todos los adaptadores|كل المحولات|সব অ্যাডাপ্টার|Todos os adaptadores|Все адаптеры|تمام اڈاپٹر
Adapter absent|适配器不存在|अडैप्टर अनुपलब्ध|Adaptador ausente|المحول غير موجود|অ্যাডাপ্টার নেই|Adaptador ausente|Адаптер отсутствует|اڈاپٹر موجود نہیں
↓ Receive|↓ 接收|↓ डाउनलोड|↓ Descarga|↓ استقبال|↓ ডাউনলোড|↓ Recepção|↓ Приём|↓ ڈاؤن لوڈ
Send ↑|发送 ↑|अपलोड ↑|Subida ↑|إرسال ↑|আপলোড ↑|Envio ↑|Отправка ↑|اپ لوڈ ↑
LAN IP|内网 IP|स्थानीय IP|IP local|IP محلي|স্থানীয় IP|IP local|Лок. IP|مقامی IP
Public IP|公网 IP|सार्वजनिक IP|IP pública|IP عام|পাবলিক IP|IP público|Внеш. IP|عوامی IP
Looking up…|正在查询…|खोज रहे हैं…|Buscando…|جارٍ البحث…|খোঁজা হচ্ছে…|Buscando…|Поиск…|تلاش جاری…
Refresh public IP|刷新公网 IP|सार्वजनिक IP रीफ़्रेश करें|Actualizar IP pública|تحديث IP العام|পাবলিক IP হালনাগাদ করুন|Atualizar IP público|Обновить внешний IP|عوامی IP تازہ کریں
Public IP unavailable|公网 IP 不可用|सार्वजनिक IP अनुपलब्ध|IP pública no disponible|IP العام غير متاح|পাবলিক IP নেই|IP público indisponível|Внешний IP недоступен|عوامی IP دستیاب نہیں
Open Resource Monitor|打开资源监视器|संसाधन मॉनिटर खोलें|Abrir Monitor de recursos|فتح مراقب الموارد|রিসোর্স মনিটর খুলুন|Abrir Monitor de Recursos|Открыть монитор ресурсов|ریسورس مانیٹر کھولیں
DISK|磁盘|डिस्क|DISCO|قرص|ডিস্ক|DISCO|ДИСК|ڈسک
DISKS|磁盘|डिस्क|DISCOS|الأقراص|ডিস্ক|DISCOS|ДИСКИ|ڈسک
All ▾|全部 ▾|सभी ▾|Todos ▾|الكل ▾|সব ▾|Todos ▾|Все ▾|تمام ▾
All volumes|所有卷|सभी वॉल्यूम|Todos los volúmenes|كل وحدات التخزين|সব ভলিউম|Todos os volumes|Все тома|تمام والیوم
No volumes|无卷|कोई वॉल्यूम नहीं|Sin volúmenes|لا توجد وحدات تخزين|কোনো ভলিউম নেই|Sem volumes|Томов нет|کوئی والیوم نہیں
Visible volumes|可见卷|दिख रहे वॉल्यूम|Volúmenes visibles|وحدات التخزين الظاهرة|দৃশ্যমান ভলিউম|Volumes visíveis|Видимые тома|ظاہر والیوم
Volumes hidden|卷已隐藏|वॉल्यूम छिपे हैं|Volúmenes ocultos|وحدات التخزين مخفية|ভলিউম লুকানো|Volumes ocultos|Тома скрыты|والیوم پوشیدہ ہیں
Activity 0–100%|活动 0–100%|गतिविधि 0–100%|Actividad 0–100 %|النشاط 0–100%|সক্রিয়তা ০–১০০%|Atividade 0–100%|Активность 0–100%|سرگرمی 0–100%
Graphics card|显卡|ग्राफ़िक्स कार्ड|Tarjeta gráfica|بطاقة الرسومات|গ্রাফিক্স কার্ড|Placa de vídeo|Видеокарта|گرافکس کارڈ
Load|负载|लोड|Carga|الحمل|লোড|Carga|Нагрузка|لوڈ
Shared|共享|साझा|Compartida|مشتركة|শেয়ার করা|Compartilhada|Общая|مشترکہ
Temperature|温度|तापमान|Temperatura|الحرارة|তাপমাত্রা|Temperatura|Температура|درجہ حرارت
Fan|风扇|पंखा|Ventilador|المروحة|ফ্যান|Ventoinha|Вентилятор|پنکھا
No GPU|无 GPU|कोई GPU नहीं|Sin GPU|لا يوجد GPU|GPU নেই|Sem GPU|Нет GPU|GPU نہیں
GPU absent|GPU 不存在|GPU उपलब्ध नहीं|GPU ausente|GPU غير موجود|GPU অনুপস্থিত|GPU ausente|GPU отсутствует|GPU موجود نہیں
POWER|功率|बिजली|POTENCIA|القدرة|বিদ্যুৎ|POTÊNCIA|МОЩН.|بجلی
Total ▾|总计 ▾|कुल ▾|Total ▾|الإجمالي ▾|মোট ▾|Total ▾|Всего ▾|کل ▾
Estimated total|估算总功率|अनुमानित कुल|Total estimado|إجمالي تقديري|আনুমানিক মোট|Total estimado|Расчётный итог|تخمینی کل
Measured total|实测总功率|मापा गया कुल|Total medido|إجمالي مقاس|পরিমাপ করা মোট|Total medido|Измеренный итог|ناپا گیا کل
Total|总计|कुल|Total|الإجمالي|মোট|Total|Всего|کل
Displayed device|显示的设备|दिखाया गया उपकरण|Dispositivo mostrado|الجهاز المعروض|প্রদর্শিত ডিভাইস|Dispositivo exibido|Отображаемое устройство|دکھایا گیا آلہ
Device absent ▾|设备不存在 ▾|उपकरण अनुपलब्ध ▾|Dispositivo ausente ▾|الجهاز غير موجود ▾|ডিভাইস নেই ▾|Dispositivo ausente ▾|Нет устройства ▾|آلہ موجود نہیں ▾
Estimated|估算|अनुमानित|Estimado|تقديري|আনুমানিক|Estimado|Расчёт|تخمینی
Sensor|传感器|सेंसर|Sensor|مستشعر|সেন্সর|Sensor|Датчик|سینسر
Measuring…|正在测量…|माप रहे हैं…|Midiendo…|جارٍ القياس…|মাপা হচ্ছে…|Medindo…|Измерение…|پیمائش جاری…
Board, RAM, fans|主板、内存、风扇|मदरबोर्ड, RAM, पंखे|Placa, RAM y ventiladores|اللوحة وRAM والمراوح|মাদারবোর্ড, RAM, ফ্যান|Placa, RAM, ventoinhas|Плата, ОЗУ, вентиляторы|مدربورڈ، RAM، پنکھے
Battery |电池 |बैटरी |Batería |بطارية |ব্যাটারি |Bateria |Батарея |بیٹری 
Disk |磁盘 |डिस्क |Disco |القرص |ডিস্ক |Disco |Диск |ڈسک 
Page |分页 |पेज |Pág. |ترحيل |পেজ |Pág. |ФП |صفحہ 
Idle|空闲|निष्क्रिय|En reposo|خامل|নিষ্ক্রিয়|Ocioso|Простой|غیر فعال
Unavailable|不可用|अनुपलब्ध|No disponible|غير متاح|অনুপলব্ধ|Indisponível|Недоступно|دستیاب نہیں
No VRAM|无 VRAM|VRAM नहीं|Sin VRAM|لا توجد VRAM|VRAM নেই|Sem VRAM|Нет VRAM|VRAM نہیں
Admin needed|需要管理员权限|व्यवस्थापक चाहिए|Requiere permisos|يلزم مسؤول|অ্যাডমিন প্রয়োজন|Requer administrador|Нужен админ|ایڈمن درکار
ETW unavailable|ETW 不可用|ETW अनुपलब्ध|ETW no disponible|ETW غير متاح|ETW নেই|ETW indisponível|ETW недоступно|ETW دستیاب نہیں
Starting…|正在启动…|शुरू हो रहा है…|Iniciando…|جارٍ البدء…|চালু হচ্ছে…|Iniciando…|Запуск…|شروع ہو رہا ہے…
Reset peaks|重置峰值|अधिकतम रीसेट करें|Reiniciar máximos|تصفير القيم القصوى|সর্বোচ্চ মান রিসেট করুন|Zerar máximos|Сбросить максимумы|زیادہ سے زیادہ قدریں دوبارہ مقرر کریں
Reset|已重置|रीसेट हुआ|Reiniciado|تم التصفير|রিসেট হয়েছে|Zerado|Сброшено|ری سیٹ ہوا
Restart widgets as administrator|以管理员权限重启小组件|विजेट व्यवस्थापक के रूप में पुनः शुरू करें|Reiniciar widgets como administrador|إعادة تشغيل الأدوات كمسؤول|উইজেটগুলো অ্যাডমিন হিসেবে পুনরায় চালান|Reiniciar widgets como administrador|Перезапустить виджеты от администратора|ویجٹس بطور ایڈمن دوبارہ چلائیں
CLOCK|时钟|घड़ी|RELOJ|الساعة|ঘড়ি|RELÓGIO|ЧАСЫ|گھڑی
Week|周|सप्ताह|Semana|الأسبوع|সপ্তাহ|Semana|Неделя|ہفتہ
Show widgets|显示小组件|विजेट दिखाएँ|Mostrar widgets|إظهار الأدوات|উইজেট দেখান|Mostrar widgets|Показать виджеты|ویجٹس دکھائیں
Hide widgets|隐藏小组件|विजेट छिपाएँ|Ocultar widgets|إخفاء الأدوات|উইজেট লুকান|Ocultar widgets|Скрыть виджеты|ویجٹس چھپائیں
Show tray icon|显示托盘图标|ट्रे आइकन दिखाएँ|Mostrar icono de notificación|إظهار أيقونة الإعلام|ট্রে আইকন দেখান|Mostrar ícone da bandeja|Показать значок в трее|ٹرے کا آئیکن دکھائیں
Hide tray icon|隐藏托盘图标|ट्रे आइकन छिपाएँ|Ocultar icono de notificación|إخفاء أيقونة الإعلام|ট্রে আইকন লুকান|Ocultar ícone da bandeja|Скрыть значок в трее|ٹرے کا آئیکن چھپائیں
 (offline)| (离线)| (ऑफ़लाइन)| (sin conexión)| (غير متصل)| (অফলাইন)| (offline)| (не в сети)| (آف لائن)
Auto · Offline|自动 · 离线|स्वतः · ऑफ़लाइन|Auto · Sin conexión|تلقائي · غير متصل|স্বয়ং · অফলাইন|Auto · Offline|Авто · Не в сети|خودکار · آف لائن
Auto · |自动 · |स्वतः · |Auto · |تلقائي · |স্বয়ং · |Auto · |Авто · |خودکار · 
Local IP: |本地 IP: |स्थानीय IP: |IP local: |IP محلي: |স্থানীয় IP: |IP local: |Локальный IP: |مقامی IP: 
Temp. — ▾|温度 — ▾|ताप — ▾|Temp. — ▾|حرارة — ▾|তাপ — ▾|Temp. — ▾|Темп. — ▾|حرارت — ▾
Fan — ▾|风扇 — ▾|पंखा — ▾|Vent. — ▾|مروحة — ▾|ফ্যান — ▾|Vent. — ▾|Вент. — ▾|پنکھا — ▾
Fan —|风扇 —|पंखा —|Vent. —|مروحة —|ফ্যান —|Vent. —|Вент. —|پنکھا —
Enable HWiNFO or Libre Hardware Monitor sensors|启用 HWiNFO 或 Libre Hardware Monitor 传感器|HWiNFO या Libre Hardware Monitor सेंसर चालू करें|Activa los sensores en HWiNFO o Libre Hardware Monitor|فعّل المستشعرات في HWiNFO أو Libre Hardware Monitor|HWiNFO বা Libre Hardware Monitor-এর সেন্সর চালু করুন|Ative os sensores no HWiNFO ou Libre Hardware Monitor|Включите датчики HWiNFO или Libre Hardware Monitor|HWiNFO یا Libre Hardware Monitor سینسر فعال کریں
Looking up public IP…|正在查询公网 IP…|सार्वजनिक IP खोज रहे हैं…|Buscando IP pública…|جارٍ البحث عن IP العام…|পাবলিক IP খোঁজা হচ্ছে…|Buscando IP público…|Поиск внешнего IP…|عوامی IP کی تلاش…
Refresh failed. Click to retry.|刷新失败。点击重试。|रीफ़्रेश विफल। फिर क्लिक करें।|Error de actualización. Pulsa para reintentar.|فشل التحديث. انقر لإعادة المحاولة.|হালনাগাদ ব্যর্থ। আবার ক্লিক করুন।|Falha ao atualizar. Clique para tentar de novo.|Ошибка обновления. Нажмите для повтора.|تازہ کاری ناکام۔ دوبارہ کلک کریں۔
Run Top as administrator for per-process rates.|以管理员权限运行以查看各进程速率。|प्रति प्रक्रिया गति के लिए व्यवस्थापक के रूप में चलाएँ।|Ejecuta como administrador para ver la velocidad por proceso.|شغّله كمسؤول لعرض معدل كل عملية.|প্রতি প্রসেসের গতি দেখতে অ্যাডমিন হিসেবে চালান।|Execute como administrador para ver a taxa por processo.|Запустите от администратора для статистики процессов.|ہر عمل کی رفتار کے لیے بطور ایڈمن چلائیں۔
No CPU temperature sensor found.|未找到 CPU 温度传感器。|CPU तापमान सेंसर नहीं मिला।|No se encontró un sensor de temperatura de CPU.|لم يُعثر على مستشعر حرارة CPU.|CPU তাপমাত্রা সেন্সর পাওয়া যায়নি।|Sensor de temperatura da CPU não encontrado.|Датчик температуры ЦП не найден.|CPU حرارت کا سینسر نہیں ملا۔
No CPU fan identified. Rename a generic reading CPU Fan in the sensor tool.|未识别 CPU 风扇。可在传感器工具中将对应读数重命名为 CPU Fan。|CPU पंखा नहीं मिला। सेंसर टूल में सही रीडिंग का नाम CPU Fan रखें।|No se identificó el ventilador. Renombra su lectura a CPU Fan en la herramienta de sensores.|لم تُحدد مروحة المعالج. سمّ قراءتها CPU Fan في أداة المستشعرات.|CPU ফ্যান শনাক্ত হয়নি। সেন্সর টুলে রিডিংটির নাম CPU Fan দিন।|Ventoinha da CPU não identificada. Renomeie a leitura para CPU Fan na ferramenta de sensores.|Вентилятор ЦП не распознан. Переименуйте его показание в CPU Fan.|CPU پنکھا نہیں ملا۔ سینسر ٹول میں متعلقہ ریڈنگ کا نام CPU Fan رکھیں۔
Open this launcher with the same permissions as DeskVigie.|请使用与 DeskVigie 相同的权限运行启动器。|लॉन्चर को DeskVigie जैसी अनुमतियों से चलाएँ।|Abre este lanzador con los mismos permisos que DeskVigie.|افتح المشغّل بنفس صلاحيات DeskVigie.|DeskVigie-এর মতো একই অনুমতি দিয়ে লঞ্চার চালান।|Abra o iniciador com as mesmas permissões do DeskVigie.|Откройте программу запуска с теми же правами, что и DeskVigie.|لانچر DeskVigie جیسے اختیارات کے ساتھ کھولیں۔
sensor_help|在 HWiNFO 中启用小组件报告并选择需要的传感器。Libre Hardware Monitor：启用本地服务器 127.0.0.1:8085。磁盘温度取决于 Windows 或传感器工具。实测总功率需要输入功率传感器。≈ 表示估算。Top NET 可能需要管理员权限。|HWiNFO में गैजेट रिपोर्टिंग चालू करें और सेंसर चुनें। Libre Hardware Monitor का स्थानीय सर्वर 127.0.0.1:8085 चालू करें। डिस्क का तापमान Windows या सेंसर टूल पर निर्भर है। कुल बिजली मापने के लिए इनपुट पावर सेंसर चाहिए। ≈ अनुमान है। Top NET को व्यवस्थापक अनुमति की आवश्यकता हो सकती है।|En HWiNFO, activa los informes para gadgets y elige los sensores. En Libre Hardware Monitor, activa el servidor local 127.0.0.1:8085. La temperatura del disco depende de Windows o de una herramienta de sensores. La potencia total medida requiere un sensor de entrada. ≈ indica una estimación. Top NET puede requerir permisos de administrador.|فعّل تقارير الأدوات في HWiNFO واختر المستشعرات. في Libre Hardware Monitor فعّل الخادم المحلي 127.0.0.1:8085. حرارة القرص تعتمد على Windows أو أداة المستشعرات. قياس الإجمالي يتطلب مستشعر قدرة دخل. الرمز ≈ يعني تقديراً. قد يلزم تشغيل Top NET كمسؤول.|HWiNFO-তে গ্যাজেট রিপোর্টিং চালু করে সেন্সর বাছুন। Libre Hardware Monitor-এ স্থানীয় সার্ভার 127.0.0.1:8085 চালু করুন। ডিস্কের তাপমাত্রা Windows বা সেন্সর টুলের ওপর নির্ভর করে। মোট শক্তি মাপতে ইনপুট পাওয়ার সেন্সর চাই। ≈ মানে অনুমান। Top NET চালাতে অ্যাডমিন অনুমতি লাগতে পারে।|No HWiNFO, ative os relatórios para gadgets e escolha os sensores. No Libre Hardware Monitor, ative o servidor local 127.0.0.1:8085. A temperatura dos discos depende do Windows ou da ferramenta de sensores. A medição da potência total exige um sensor de entrada. ≈ indica estimativa. O Top NET pode exigir privilégios de administrador.|В HWiNFO включите передачу данных виджетам и выберите датчики. В Libre Hardware Monitor включите локальный сервер 127.0.0.1:8085. Температуру дисков предоставляет Windows или программа датчиков. Для измерения общей мощности нужен датчик входной мощности. ≈ означает оценку. Top NET может требовать права администратора.|HWiNFO میں گیجٹ رپورٹنگ فعال کریں اور سینسر منتخب کریں۔ Libre Hardware Monitor میں مقامی سرور 127.0.0.1:8085 فعال کریں۔ ڈسک کی حرارت Windows یا سینسر ٹول پر منحصر ہے۔ کل بجلی ناپنے کو ان پٹ پاور سینسر چاہیے۔ ≈ تخمینہ ہے۔ Top NET کو ایڈمن اختیار درکار ہو سکتا ہے۔";
        foreach(string row in data.Split('\n'))
        {
            string[] parts=row.TrimEnd('\r').Split('|');
            if(parts.Length!=9)throw new FormatException("Invalid language entry: "+parts[0]);
            var translations=new string[8];
            Array.Copy(parts,1,translations,0,8);
            result.Add(parts[0],translations);
        }
        return result;
    }
}
