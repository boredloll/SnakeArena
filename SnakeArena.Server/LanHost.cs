using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

internal static class LanHost
{
    // Режим локальной сети включается явно. Сервер слушает loopback и при наличии один частный IPv4-адрес.
    public static string[] ChooseUrls()
    {
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(a => (n.Name, a.Address)))
            .Where(a => IsPrivate(a.Address)).DistinctBy(a => a.Address).ToArray();
        const string local = "http://127.0.0.1:5055";
        if (addresses.Length == 0) return [local];

        Console.WriteLine("Snake Arena — резервный сервер");
        Console.WriteLine("0. Только этот компьютер (Enter)");
        for (int i = 0; i < addresses.Length; i++)
            Console.WriteLine($"{i + 1}. {addresses[i].Name} — {addresses[i].Address}");
        while (true)
        {
            Console.Write("Для игры с других компьютеров введите номер общей сети и нажмите Enter: ");
            var answer = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(answer) || answer == "0") return [local];
            if (int.TryParse(answer, out int index) && index >= 1 && index <= addresses.Length)
                return [local, $"http://{addresses[index - 1].Address}:5055"];
            Console.WriteLine("Выберите номер из списка.");
        }
    }

    private static bool IsPrivate(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork &&
        address.GetAddressBytes() is [10, ..] or [192, 168, ..] or [172, >= 16 and <= 31, ..];
}
