// Models.cs

// Define o namespace com o nome do seu projeto. 
// Isso é importante para que as classes sejam reconhecidas no Program.cs.
namespace HashtagGeneratorApi;

/// <summary>
/// Representa o corpo da requisição POST que a nossa Minimal API receberá.
/// </summary>
public record HashtagRequest(
    string Text, // O texto de entrada para gerar as hashtags
    int Count = 5 // Quantidade desejada de hashtags (default: 5)
);

/// <summary>
/// Representa o corpo da resposta que a nossa Minimal API retornará.
/// </summary>
public record HashtagResponse(
    List<string> Hashtags // A lista final de hashtags geradas
);

/// <summary>
/// Representa o formato JSON estruturado que esperamos que o Ollama retorne.
/// A propriedade deve ser minúscula (snake_case) para mapear o JSON do Ollama.
/// </summary>
public record OllamaStructuredResponse(
    List<string> hashtags
);