using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OopMonitoringLab
{
    // ==========================
    // 1. МОДЕЛЬ ЗАПРОСА И ОТВЕТА
    // ==========================
    public class Request
    {
        public string ServiceName { get; set; } = string.Empty;
        public int PayloadSize { get; set; }
        public int? DeadlineMs { get; set; }

        public Request(string serviceName, int payloadSize, int? deadlineMs = null)
        {
            ServiceName = serviceName;
            PayloadSize = payloadSize;
            DeadlineMs = deadlineMs;
        }
    }

    public class Response
    {
        public bool IsSuccess { get; set; }
        public int LatencyMs { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }

        public Response(bool isSuccess, int latencyMs, string? errorCode = null, string? errorMessage = null)
        {
            IsSuccess = isSuccess;
            LatencyMs = latencyMs;
            ErrorCode = errorCode;
            ErrorMessage = errorMessage;
        }
    }

    // ==========================
    // 2. ЛОГИРОВАНИЕ (Вар. 10)
    // ==========================
    public interface ILogger
    {
        void Log(Request request, Response response, string serviceName);
    }

    public class ConsoleLogger : ILogger
    {
        public void Log(Request request, Response response, string serviceName)
        {
            Console.ForegroundColor = response.IsSuccess ? ConsoleColor.Green : ConsoleColor.Red;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{serviceName}] " +
                              $"Статус: {(response.IsSuccess ? "УСПЕХ" : "ОШИБКА")}, " +
                              $"Задержка: {response.LatencyMs}мс, " +
                              $"Размер: {request.PayloadSize}байт, " +
                              $"Код ошибки: {response.ErrorCode ?? "НЕТ"}");
            Console.ResetColor();
        }
    }

    public class FileLogger : ILogger
    {
        private readonly string _logFilePath;

        public FileLogger(string logFilePath = "service_log.txt")
        {
            _logFilePath = logFilePath;

            // Заголовок лога при первом запуске
            if (!File.Exists(_logFilePath))
            {
                File.WriteAllText(_logFilePath,
                    "Время;Сервис;Статус;Задержка(мс);Размер(байт);Код ошибки;Сообщение\n");
            }
        }

        public void Log(Request request, Response response, string serviceName)
        {
            string logEntry =
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss};" +
                $"{serviceName};" +
                $"{(response.IsSuccess ? "SUCCESS" : "ERROR")};" +
                $"{response.LatencyMs};" +
                $"{request.PayloadSize};" +
                $"{response.ErrorCode ?? "NONE"};" +
                $"{response.ErrorMessage ?? "NONE"}\n";

            File.AppendAllText(_logFilePath, logEntry);
        }
    }

    public class CompositeLogger : ILogger
    {
        private readonly List<ILogger> _loggers = new List<ILogger>();

        public CompositeLogger(params ILogger[] loggers)
        {
            _loggers.AddRange(loggers);
        }

        public void Log(Request request, Response response, string serviceName)
        {
            foreach (var logger in _loggers)
            {
                logger.Log(request, response, serviceName);
            }
        }
    }

    // ======================
    // 3. ИНТЕРФЕЙС СЕРВИСА
    // ======================
    public interface IService
    {
        string Name { get; }
        int BaseLatencyMs { get; }
        double FailureProbability { get; }

        Response Process(Request request);
    }

    // =======================
    // 4. БАЗОВЫЙ КЛАСС СЕРВИСА
    // =======================
    public abstract class ServiceBase : IService
    {
        public string Name { get; protected set; }
        public int BaseLatencyMs { get; protected set; }
        public double FailureProbability { get; protected set; }

        protected static readonly Random _random = new Random();
        private static readonly string[] _errorCodes = { "TIMEOUT", "BAD_REQUEST", "INTERNAL_ERROR", "UNAVAILABLE" };

        // Добавляем логгер (инъекция зависимости)
        protected ILogger Logger { get; }

        protected ServiceBase(string name, int baseLatencyMs, double failureProbability, ILogger logger)
        {
            Name = name;
            BaseLatencyMs = baseLatencyMs;
            FailureProbability = failureProbability;
            Logger = logger;
        }

        public virtual Response Process(Request request)
        {
            int actualLatency = CalculateLatency();
            bool isSuccess = _random.NextDouble() >= FailureProbability;

            Response response;
            if (isSuccess)
            {
                response = new Response(true, actualLatency);
            }
            else
            {
                string errorCode = _errorCodes[_random.Next(_errorCodes.Length)];
                response = new Response(false, actualLatency, errorCode, $"Ошибка при обработке запроса сервисом {Name}");
            }

            // Используем переданный логгер вместо Console.WriteLine
            Logger.Log(request, response, Name);

            return response;
        }

        protected virtual int CalculateLatency()
        {
            int deviation = (int)(BaseLatencyMs * 0.3);
            return BaseLatencyMs + _random.Next(-deviation, deviation + 1);
        }
    }

    // Пример конкретного сервиса №1
    public class FastService : ServiceBase
    {
        public FastService(ILogger logger)
            : base("FastService", baseLatencyMs: 50, failureProbability: 0.05, logger)
        {
        }
    }

    // Пример конкретного сервиса №2
    public class SlowService : ServiceBase
    {
        public SlowService(ILogger logger)
            : base("SlowService", baseLatencyMs: 200, failureProbability: 0.15, logger)
        {
        }

        protected override int CalculateLatency()
        {
            int deviation = (int)(BaseLatencyMs * 0.5);
            return BaseLatencyMs + _random.Next(-deviation, deviation + 1);
        }
    }

    // ==============================
    // 5. МЕТРИКИ И СБОР НАБЛЮДАЕМОСТИ
    // ==============================
    public class ServiceMetrics
    {
        public string ServiceName { get; }

        public int TotalRequests { get; private set; }
        public int SuccessfulRequests { get; private set; }
        public int FailedRequests { get; private set; }

        public double ErrorRate => TotalRequests == 0 ? 0.0 : (double)FailedRequests / TotalRequests;

        private long _totalLatencyMs;
        public double AverageLatencyMs => TotalRequests == 0 ? 0.0 : (double)_totalLatencyMs / TotalRequests;

        public int MaxLatencyMs { get; private set; }

        public ServiceMetrics(string serviceName)
        {
            ServiceName = serviceName;
        }

        public void Update(Response response)
        {
            TotalRequests++;

            if (response.IsSuccess)
            {
                SuccessfulRequests++;
            }
            else
            {
                FailedRequests++;
            }

            _totalLatencyMs += response.LatencyMs;
            if (response.LatencyMs > MaxLatencyMs)
            {
                MaxLatencyMs = response.LatencyMs;
            }
        }
    }

    public interface IMetricsCollector
    {
        void RegisterService(IService service);
        void Record(Request request, Response response);
        IReadOnlyCollection<ServiceMetrics> GetCurrentMetrics();
    }

    public class InMemoryMetricsCollector : IMetricsCollector
    {
        private readonly Dictionary<string, ServiceMetrics> _metricsByService = new Dictionary<string, ServiceMetrics>();

        public void RegisterService(IService service)
        {
            if (!_metricsByService.ContainsKey(service.Name))
            {
                _metricsByService[service.Name] = new ServiceMetrics(service.Name);
            }
        }

        public void Record(Request request, Response response)
        {
            if (_metricsByService.TryGetValue(request.ServiceName, out var metrics))
            {
                metrics.Update(response);
            }
        }

        public IReadOnlyCollection<ServiceMetrics> GetCurrentMetrics()
        {
            return _metricsByService.Values;
        }
    }

    // ============================
    // 6. ОЦЕНКА "ЗДОРОВЬЯ" СЕРВИСА
    // ============================
    public enum ServiceHealth
    {
        Healthy,
        Degraded,
        Unhealthy
    }

    public class ServiceHealthEvaluator
    {
        public double MaxHealthyErrorRate { get; set; } = 0.05;
        public double MaxDegradedErrorRate { get; set; } = 0.20;

        public int MaxHealthyLatencyMs { get; set; } = 150;
        public int MaxDegradedLatencyMs { get; set; } = 400;

        public ServiceHealth Evaluate(ServiceMetrics metrics)
        {
            bool isErrorRateHealthy = metrics.ErrorRate <= MaxHealthyErrorRate;
            bool isErrorRateDegraded = metrics.ErrorRate <= MaxDegradedErrorRate;
            bool isLatencyHealthy = metrics.AverageLatencyMs <= MaxHealthyLatencyMs;
            bool isLatencyDegraded = metrics.AverageLatencyMs <= MaxDegradedLatencyMs;

            if (isErrorRateHealthy && isLatencyHealthy)
            {
                return ServiceHealth.Healthy;
            }
            else if ((!isErrorRateHealthy || !isLatencyHealthy) && isErrorRateDegraded && isLatencyDegraded)
            {
                return ServiceHealth.Degraded;
            }
            else
            {
                return ServiceHealth.Unhealthy;
            }
        }
    }

    // ======================
    // 7. КОНФИГУРАЦИЯ ЛОГГЕРА
    // ======================
    public static class LoggerFactory
    {
        public enum LoggerType
        {
            Console,
            File,
            Both
        }

        public static ILogger CreateLogger(LoggerType type = LoggerType.Both, string logFilePath = "service_log.txt")
        {
            return type switch
            {
                LoggerType.Console => new ConsoleLogger(),
                LoggerType.File => new FileLogger(logFilePath),
                LoggerType.Both => new CompositeLogger(new ConsoleLogger(), new FileLogger(logFilePath)),
                _ => new ConsoleLogger()
            };
        }
    }

    // ======================
    // 8. ГЛАВНЫЙ МОДУЛЬ (Main)
    // ======================
    public class Program
    {
        public static void Main(string[] args)
        {
            Console.WriteLine("=== Моделирование распределенной системы ===\n");
            Console.WriteLine("Вариант 10: Логирование в файл\n");

            // ============================================
            // КОНФИГУРАЦИЯ ЛОГГЕРА (выбор способа логирования)
            // ============================================
            // Доступные варианты: LoggerType.Console, LoggerType.File, LoggerType.Both
            var loggerType = LoggerFactory.LoggerType.Both;
            var logger = LoggerFactory.CreateLogger(loggerType, "service_log.txt");

            Console.WriteLine($"Используется логгер: {loggerType}");
            if (loggerType == LoggerFactory.LoggerType.File || loggerType == LoggerFactory.LoggerType.Both)
            {
                Console.WriteLine($"Лог файл: service_log.txt\n");
            }

            // Создание сервисов с внедрением логгера
            IService fastService = new FastService(logger);
            IService slowService = new SlowService(logger);

            // Создание сборщика метрик и регистрация сервисов
            IMetricsCollector metricsCollector = new InMemoryMetricsCollector();
            metricsCollector.RegisterService(fastService);
            metricsCollector.RegisterService(slowService);

            ServiceHealthEvaluator healthEvaluator = new ServiceHealthEvaluator();

            // Генерация списка случайных запросов
            List<Request> requests = new List<Request>();
            Random rnd = new Random();

            string[] serviceNames = { fastService.Name, slowService.Name };
            int requestCount = 80;

            for (int i = 0; i < requestCount; i++)
            {
                string randomServiceName = serviceNames[rnd.Next(serviceNames.Length)];
                int randomPayload = rnd.Next(50, 1001);
                int? randomDeadline = rnd.Next(3) == 0 ? (int?)rnd.Next(100, 501) : null;

                requests.Add(new Request(randomServiceName, randomPayload, randomDeadline));
            }

            Console.WriteLine($"Сгенерировано {requests.Count} запросов.\n");

            int outputInterval = 10;

            for (int i = 0; i < requests.Count; i++)
            {
                var request = requests[i];

                try
                {
                    IService? service = null;
                    if (request.ServiceName == fastService.Name) service = fastService;
                    else if (request.ServiceName == slowService.Name) service = slowService;

                    if (service == null)
                    {
                        Console.WriteLine($"Ошибка: Сервис с именем '{request.ServiceName}' не найден.");
                        continue;
                    }

                    Response response = service.Process(request);
                    metricsCollector.Record(request, response);

                    // Периодический вывод метрик
                    if ((i + 1) % outputInterval == 0 || i == requests.Count - 1)
                    {
                        Console.WriteLine($"\n--- Отчет после {i + 1} запросов ---");
                        var allMetrics = metricsCollector.GetCurrentMetrics();
                        foreach (var metric in allMetrics)
                        {
                            var health = healthEvaluator.Evaluate(metric);
                            ConsoleColor healthColor = health == ServiceHealth.Healthy ? ConsoleColor.Green :
                                                       health == ServiceHealth.Degraded ? ConsoleColor.Yellow :
                                                                                          ConsoleColor.Red;
                            Console.ForegroundColor = healthColor;
                            Console.WriteLine($"[{metric.ServiceName}] " +
                                              $"Запросы: {metric.TotalRequests} | " +
                                              $"Ошибки: {metric.ErrorRate:P1} | " +
                                              $"Задержка: {metric.AverageLatencyMs:F1} мс | " +
                                              $"Состояние: {health}");
                            Console.ResetColor();
                        }
                        Console.WriteLine();
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Ошибка при обработке запроса #{i}: {ex.Message}");
                }
            }

            Console.WriteLine("\n" + new string('=', 60));
            Console.WriteLine("ФИНАЛЬНАЯ СТАТИСТИКА");
            Console.WriteLine(new string('=', 60));

            var finalMetrics = metricsCollector.GetCurrentMetrics().OrderBy(m => m.ServiceName);
            foreach (var metric in finalMetrics)
            {
                var health = healthEvaluator.Evaluate(metric);
                Console.WriteLine();
                Console.WriteLine($"Сервис: {metric.ServiceName}");
                Console.WriteLine($"  Всего запросов: {metric.TotalRequests}");
                Console.WriteLine($"  Успешных: {metric.SuccessfulRequests}");
                Console.WriteLine($"  Ошибок: {metric.FailedRequests} ({metric.ErrorRate:P1})");
                Console.WriteLine($"  Средняя задержка: {metric.AverageLatencyMs:F1} мс");
                Console.WriteLine($"  Максимальная задержка: {metric.MaxLatencyMs} мс");
                Console.ForegroundColor = health == ServiceHealth.Healthy ? ConsoleColor.Green :
                                         health == ServiceHealth.Degraded ? ConsoleColor.Yellow :
                                                                              ConsoleColor.Red;
                Console.WriteLine($"  Состояние здоровья: {health}");
                Console.ResetColor();
            }

            Console.WriteLine("\nМоделирование завершено.");

            // Вывод информации о логе
            if (loggerType == LoggerFactory.LoggerType.File || loggerType == LoggerFactory.LoggerType.Both)
            {
                Console.WriteLine($"\nЛоги сохранены в файл: service_log.txt");
                Console.WriteLine("Формат лога: CSV с разделителем ';'");
                Console.WriteLine("Структура: Время;Сервис;Статус;Задержка(мс);Размер(байт);Код ошибки;Сообщение");

                // Показать последние 5 записей из файла
                try
                {
                    if (File.Exists("service_log.txt"))
                    {
                        var lines = File.ReadAllLines("service_log.txt");
                        if (lines.Length > 1)
                        {
                            Console.WriteLine("\nПоследние 5 записей в логе:");
                            int start = Math.Max(1, lines.Length - 5);
                            for (int i = start; i < lines.Length; i++)
                            {
                                Console.WriteLine($"  {lines[i]}");
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Не удалось прочитать лог файл: {ex.Message}");
                }
            }
        }
    }
}