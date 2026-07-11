using System.Globalization;

namespace TIC.Tray.Resources;

public static class WizardStrings
{
    private static bool IsArabic => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "ar";

    public static string Title => IsArabic ? "إعداد ربط طاولة — سبيدو" : "Tawlah — Speedo Setup";
    public static string StepPair => IsArabic ? "١) الربط بطاولة" : "1) Pair with Tawlah";
    public static string StepSql => IsArabic ? "٢) قاعدة سبيدو" : "2) Speedo database";
    public static string StepTest => IsArabic ? "٣) التحقق" : "3) Verify";
    public static string StepRun => IsArabic ? "٤) التشغيل" : "4) Go live";
    public static string PairHint => IsArabic
        ? "من لوحة طاولة: إعدادات → ربط سبيدو → إنشاء كود. أدخل الكود هنا:"
        : "From Tawlah dashboard: Settings → Speedo connector → Create code. Enter it here:";
    public static string PairCode => IsArabic ? "كود الربط" : "Pairing code";
    public static string PairBtn => IsArabic ? "ربط" : "Pair";
    public static string SqlHint => IsArabic ? "اختر سيرفر SQL وقاعدة سبيدو:" : "Select SQL Server and Speedo database:";
    public static string DiscoverBtn => IsArabic ? "اكتشاف تلقائي" : "Auto-discover";
    public static string TestSqlBtn => IsArabic ? "اختبار SQL" : "Test SQL";
    public static string TestApiBtn => IsArabic ? "اختبار API" : "Test API";
    public static string CompatibilityBtn => IsArabic ? "تقرير التوافق" : "Compatibility report";
    public static string Simulation => IsArabic ? "وضع التجربة (بدون كتابة في سبيدو)" : "Simulation mode (no Speedo writes)";
    public static string InstallBtn => IsArabic ? "تثبيت الخدمة وتشغيلها" : "Install & start service";
    public static string FinishBtn => IsArabic ? "إنهاء" : "Finish";
    public static string NextBtn => IsArabic ? "التالي" : "Next";
    public static string BackBtn => IsArabic ? "رجوع" : "Back";
    public static string Success => IsArabic ? "TIC جاهز — الطلبات ستصل لسبيدو تلقائياً." : "TIC is ready — orders will sync to Speedo automatically.";
    public static string Elevate => IsArabic ? "يتطلب صلاحيات المسؤول — سيتم إعادة التشغيل كمسؤول." : "Administrator rights required — relaunching elevated.";
}
