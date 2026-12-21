using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

internal static class LanHost
{
    // LAN hosting is opt-in. Never listen on all adapters or on a public address.
    public static string[]? ChooseUrls()
    {
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(a => (n.Name, a.Address)))
            .Where(a => IsPrivate(a.Address)).DistinctBy(a => a.Address).ToArray();
        if (addresses.Length == 0)
        {
            Console.WriteLine("Нет подключения к локальной сети. Проверьте Wi-Fi или кабель.");
            return null;
        }
        int index = 1;
        if (addresses.Length > 1)
        {
            Console.WriteLine("Выберите сеть, в которой находятся другие игроки.");
            for (int i = 0; i < addresses.Length; i++)
                Console.WriteLine($"{i + 1}. {addresses[i].Name}  {addresses[i].Address}");
            Console.Write("Номер сети: ");
            if (!int.TryParse(Console.ReadLine(), out index) || index < 1 || index > addresses.Length)
            {
                Console.WriteLine("Сеть не выбрана.");
                return null;
            }
        }
        return ["http://127.0.0.1:5055", $"http://{addresses[index - 1].Address}:5055"];
    }

    private static bool IsPrivate(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork &&
        address.GetAddressBytes() is [10, ..] or [192, 168, ..] or [172, >= 16 and <= 31, ..];
}
