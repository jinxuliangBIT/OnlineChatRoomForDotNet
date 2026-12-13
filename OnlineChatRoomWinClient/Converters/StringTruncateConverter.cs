using System;
using System.Globalization;
using System.Windows.Data;

namespace OnlineChatRoomWinClient.Converters
{
    public class StringTruncateConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is string str)
            {
                int maxLen = int.TryParse(parameter?.ToString(), out int n) ? n : 12;
                return str.Length > maxLen ? str[..maxLen] + "..." : str;
            }
            return value;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
