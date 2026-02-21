using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

internal class Program
{
    private static TelegramBotClient botClient;
    private static HttpClient httpClient;
    private static readonly SemaphoreSlim _semaphore = new SemaphoreSlim(1, 1); // Для синхронизации

    private static async Task Main(string[] args)
    {
        // Настройка прокси (ОДИН РАЗ)
        var proxy = new WebProxy()
        {
            Address = new Uri("http://pr.stranik.dev:50628"),
            BypassProxyOnLocal = false,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(userName: "progtime", password: "HvHrfknNd4"),
        };

        var httpClientHandler = new HttpClientHandler()
        {
            Proxy = proxy,
            ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };

        // СОЗДАЕМ HTTPCLIENT ТОЛЬКО ОДИН РАЗ
        httpClient = new HttpClient(httpClientHandler, true);
        
        // Читаем токен из файла
        string token = File.ReadAllText("token.txt");
        botClient = new TelegramBotClient(token);

        var me = await botClient.GetMe();
        Console.WriteLine($"Hello, world! I am user {me.Id}");

        botClient.OnMessage += OnMessage;
        botClient.OnUpdate += OnUpdate;
        botClient.OnError += OnError;

        Console.ReadLine();
    }

    static async Task OnMessage(Message msg, UpdateType type)
    {
        if (msg.Text == "/start")
        {
            await botClient.SendMessage(
                msg.Chat.Id,
                "Начинаем? ",
                replyMarkup: new InlineKeyboardMarkup(
                    new[] { new[] { InlineKeyboardButton.WithCallbackData("Случайный пес 🐶", "random") } }
                )
            );
        }
    }

    static async Task OnUpdate(Update update)
    {
        if (update is { CallbackQuery: { } query })
        {
            try
            {
                // СРАЗУ отвечаем на callback, чтобы не истек таймаут
                await botClient.AnswerCallbackQuery(query.Id);
                
                switch (query.Data)
                {
                    case "random":
                        await SendRandomDog(query.Message.Chat.Id, query.Id);
                        await botClient.EditMessageReplyMarkup(
                            query.Message.Chat.Id,
                            query.Message.MessageId,
                            null
                        );
                        break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка в OnUpdate: {ex.Message}");
            }
        }
    }

    static async Task OnError(Exception exception, HandleErrorSource source)
    {
        Console.WriteLine($"Ошибка: {exception.Message}");
    }

    static async Task SendRandomDog(long chatId, string queryId)
    {
        try
        {
            // Используем семафор для потокобезопасности (опционально)
            await _semaphore.WaitAsync();
            
            string json;
            try
            {
                json = await httpClient.GetStringAsync("https://dog.ceo/api/breeds/image/random");
            }
            finally
            {
                _semaphore.Release();
            }
            
            var dogResponse = JsonConvert.DeserializeObject<DogResponse>(json);
            
            // Проверяем, что получили ответ
            if (dogResponse?.Message == null)
            {
                await botClient.SendMessage(chatId, "Не удалось получить фото собаки :(");
                return;
            }

            await botClient.SendPhoto(
                chatId,
                dogResponse.Message,
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[] { InlineKeyboardButton.WithCallbackData("Еще фото", "random") }
                })
            );
            
            // Отвечаем на callback (можно с сообщением)
            await botClient.AnswerCallbackQuery(queryId, "Держи фотку собаки!");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Ошибка HTTP запроса: {ex.Message}");
            await botClient.SendMessage(chatId, "Ошибка при загрузке фото. Попробуй позже.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Неожиданная ошибка: {ex.Message}");
            await botClient.SendMessage(chatId, "Произошла ошибка. Попробуй еще раз.");
        }
    }
}

class DogResponse
{
    public string Message { get; set; }
    public string Status { get; set; }
}