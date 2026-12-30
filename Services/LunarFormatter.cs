using System;
using System.Globalization;

namespace YeGoPanel.Services;

public static class LunarFormatter
{
    private static readonly string[] MonthNames = { "正", "二", "三", "四", "五", "六", "七", "八", "九", "十", "冬", "腊" };

    private static readonly string[] DayNames =
    {
        "初一", "初二", "初三", "初四", "初五", "初六", "初七", "初八", "初九", "初十",
        "十一", "十二", "十三", "十四", "十五", "十六", "十七", "十八", "十九", "二十",
        "廿一", "廿二", "廿三", "廿四", "廿五", "廿六", "廿七", "廿八", "廿九", "三十"
    };

    /// <summary>Returns a short lunar date such as "农历冬月廿一"; empty when out of range.</summary>
    public static string Format(DateTime date)
    {
        try
        {
            var cal = new ChineseLunisolarCalendar();
            int year = cal.GetYear(date);
            int month = cal.GetMonth(date);
            int day = cal.GetDayOfMonth(date);
            int leapMonth = cal.GetLeapMonth(year);
            bool isLeap = leapMonth > 0 && month == leapMonth;
            int realMonth = month;
            if (leapMonth > 0 && month >= leapMonth)
                realMonth = month - 1;
            if (realMonth < 1 || realMonth > 12 || day < 1 || day > 30) return "";

            string leap = isLeap ? "闰" : "";
            return $"农历{leap}{MonthNames[realMonth - 1]}月{DayNames[day - 1]}";
        }
        catch
        {
            return "";
        }
    }
}
