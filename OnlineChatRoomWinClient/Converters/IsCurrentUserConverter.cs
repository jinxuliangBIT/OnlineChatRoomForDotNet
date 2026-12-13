using System;
using System.Globalization;
using System.Windows.Data;

namespace OnlineChatRoomWinClient.Converters
{
    public class IsCurrentUserConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length >= 2 && values[0] is string userName && values[1] is string currentUserName)
            {
                return userName == currentUserName;
            }
            return false;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
