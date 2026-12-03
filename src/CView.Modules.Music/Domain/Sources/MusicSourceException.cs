namespace CView.Modules.Music.Domain.Sources;

/// <summary>音源检索 / 解析抛出的用户可读错误(状态行直显):适配器抛它,用例按源计成败。</summary>
public sealed class MusicSourceException(string message) : Exception(message);
