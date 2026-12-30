using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using MedievalChess.Core.Models;

namespace MedievalChess.ViewModels;

public sealed partial class BoardSquareViewModel : ObservableObject
{
    [ObservableProperty] private Square _position;
    [ObservableProperty] private bool _isLightSquare;
    [ObservableProperty] private string _rankLabel = string.Empty;
    [ObservableProperty] private string _fileLabel = string.Empty;
    [ObservableProperty] private Piece? _piece;
    [ObservableProperty] private ImageSource? _pieceImage;

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isSafeMoveMarker;
    [ObservableProperty] private bool _isSafeCaptureMarker;
    [ObservableProperty] private bool _isRiskyMoveMarker;
    [ObservableProperty] private bool _isThreatened;
    [ObservableProperty] private bool _isLastMoveFrom;
    [ObservableProperty] private bool _isLastMoveTo;
    [ObservableProperty] private bool _isHintSquare;
    [ObservableProperty] private bool _isKingInCheck;

    public BoardSquareViewModel(Square position)
    {
        _position = position;
        _isLightSquare = position.IsLightSquare;
    }
}