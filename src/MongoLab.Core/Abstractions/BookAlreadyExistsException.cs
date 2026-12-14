namespace MongoLab.Core.Abstractions;

public sealed class BookAlreadyExistsException : Exception
{
    public BookAlreadyExistsException(string title)
        : base($"Книга «{title}» уже есть в каталоге (конфликт уникального индекса)") { }
}
