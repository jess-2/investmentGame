// 서버 오류 코드 -> 사용자 안내 문구. 코드 값은 BlackWhale.Shared.ErrorCodes와 같다.
using BlackWhale.Shared;

namespace BlackWhale.UI.Presentation
{
    public static class ErrorMessages
    {
        public static string ToKorean(string errorCode)
        {
            switch (errorCode)
            {
                case "INVALID_AUGMENT": return "현재 제시된 증강을 선택하세요.";
                case "AUGMENT_ALREADY_CHOSEN": return "이미 증강 선택을 완료했습니다.";
                case "AUGMENT_ALREADY_REROLLED": return "이 후보의 다시 뽑기는 이미 사용했습니다.";
                case "NO_AUGMENT_CANDIDATES": return "새로 뽑을 증강 후보가 없습니다.";
                case "LEVERAGE_USED": return "풀베팅은 보유 중 1회(한 기업)만 사용할 수 있습니다.";
                case "LEVERAGE_BANK": return "BANK에는 레버리지를 걸 수 없습니다.";
                case "LEVERAGE_SWAP": return "교환 턴에는 레버리지를 쓸 수 없습니다.";
                case "LEVERAGE_UNAVAILABLE": return "풀베팅 증강이 있어야 레버리지를 쓸 수 있습니다.";
                case "SNIPE_USED": return "저격!은 턴마다 1번만 쓸 수 있습니다.";
                case "HALVE_USED": return "반토막!은 턴마다 1번만 쓸 수 있습니다.";
                case "REVERSE_USED": return "뒤집기!는 턴마다 1번만 쓸 수 있습니다.";
                case "REVERSE_SWAP": return "교환 턴에는 뒤집기!를 쓸 수 없습니다.";
                case "REVERSE_UNAVAILABLE": return "뒤집기! 증강이 있어야 쓸 수 있습니다.";
                case "REVERSE_INVALID_TARGET": return "뒤집기!를 쓸 수 없는 대상입니다.";
                case "HALVE_SWAP": return "교환 턴에는 반토막!을 쓸 수 없습니다.";
                case "HALVE_UNAVAILABLE": return "반토막! 증강이 있어야 쓸 수 있습니다.";
                case "HALVE_INVALID_TARGET": return "반토막!을 쓸 수 없는 대상입니다.";
                case "SNIPE_SWAP": return "교환 턴에는 저격할 수 없습니다.";
                case "SNIPE_UNAVAILABLE": return "저격! 증강이 있어야 저격할 수 있습니다.";
                case "SNIPE_INVALID_TARGET": return "저격할 수 없는 대상입니다.";
                case "SNIPE_BLOCKED": return "저격당해서 지금은 매수할 수 없습니다. (BANK는 가능, 파는 것은 가능)";
                case "DRAFT_SHARE_LIMIT": return "한 차례에는 새로 매수하는 수량을 합쳐 최대 15주까지 투자할 수 있습니다.";
                case "INVALID_LOBBY_SETTINGS": return "코인은 0~999개, 정보 범위는 0~25일, 일차당 시간은 1~60초로 입력하세요. 공개 일수는 범위 안의 날짜 수 이하여야 합니다.";
                case "SHARE_LIMIT": return "증강으로 정해진 해당 기업의 개인 보유 한도를 초과했습니다.";
                case "SHORT_LIQUIDATED": return "투자금 손실 -50%로 강제 종료된 기업은 이번 턴에 다시 매도할 수 없습니다.";
                case "PORTFOLIO_FULL": return "전체 보유량은 30주를 넘을 수 없습니다.";
                case "INVALID_DRAWING": return "그림이 올바르지 않습니다. 다시 그려 주세요.";
                case "OWN_DRAWING": return "내 그림에는 투표할 수 없습니다.";
                case "INSUFFICIENT_SHARES": return "해당 기업의 남은 주식이 부족합니다.";
                case "NO_PUBLIC_DAYS": return "설정한 일수만큼 공개할 수 없는 기업입니다. 다른 기업을 선택하세요.";
                case "NOT_ENOUGH_INFORMATION_DAYS": return "선택한 기업에 요청한 수만큼의 미공개 날짜가 남아 있지 않습니다.";
                case "STALE_DEVELOPER_STATE": return "단계가 복원되어 이전 요청을 취소했습니다. 현재 화면에서 다시 시도하세요.";
                case "DEVELOPER_ONLY": return "개발자 모드에서만 사용할 수 있습니다.";
                case "NO_PREVIOUS_PHASE": return "이번 턴에 돌아갈 이전 단계가 없습니다.";
                case "INVALID_WINDOW": return "1~30일 안에서 시작일과 끝일을 선택하세요.";
                case "PUBLIC_SELECTION_PENDING": return "4명의 공용 공개를 마친 뒤 개인 탐색을 시작합니다.";
                case "PUBLIC_SELECTION_COMPLETE": return "공용 공개가 모두 끝났습니다.";
                case "PUBLIC_WINDOW_OVERLAP": return "이미 공용 공개된 날짜와 겹칩니다. 다른 날짜를 선택하세요.";
                case "NO_INFORMATION_TARGET": return "효과를 적용할 유료 구매 정보가 없습니다. 아이템은 소모되지 않았습니다.";
                case "CATEGORY_ALREADY_USED": return "이번 턴에 같은 분류의 아이템을 이미 사용했습니다.";
                case "INVALID_ITEM": return "사용할 수 있는 보유 아이템이 아닙니다.";
                case ErrorCodes.NotEnoughCoins: return "코인이 부족합니다.";
                case "MARKET_UNAVAILABLE": return "시장 정보를 불러오지 못했습니다. 코인은 차감되지 않았습니다.";
                case ErrorCodes.AlreadyVisible: return "이미 볼 수 있는 정보입니다. 코인은 차감되지 않았습니다.";
                case ErrorCodes.InvalidBundle: return "존재하지 않는 정보 묶음입니다.";
                case ErrorCodes.InvalidCompany: return "존재하지 않는 기업입니다.";
                case ErrorCodes.WrongPhase: return "지금 단계에서는 할 수 없는 행동입니다.";
                case ErrorCodes.StaleTurn: return "이미 지난 턴의 요청입니다.";
                case ErrorCodes.CompanyFull: return "이 기업은 남은 자리가 없습니다.";
                case ErrorCodes.SelectionComplete: return "이미 기업 두 개를 모두 선택했습니다.";
                case ErrorCodes.DuplicateCompany: return "이미 선택한 기업입니다.";
                case ErrorCodes.NotYourTurn: return "지금은 내 차례가 아닙니다.";
                case ErrorCodes.InvalidHoldingDays: return "보유 기간은 5~10일이어야 합니다.";
                case ErrorCodes.TooManyIntervals: return "기업마다 거래 구간은 최대 2개입니다.";
                case ErrorCodes.OverlappingIntervals: return "거래 구간이 겹칩니다. 시가 진입에서는 청산한 다음 날부터 다시 진입하세요.";
                case ErrorCodes.InvalidRatio: return "투자 비율은 5:5, 6:4, 7:3 중 하나여야 합니다.";
                case ErrorCodes.InvalidDay: return "날짜는 0~30일 정수이며 청산일이 진입일보다 뒤여야 합니다.";
                case ErrorCodes.CompanyNotSelected: return "선택한 두 기업에만 투자할 수 있습니다.";
                case ErrorCodes.MissingInterval: return "기업마다 거래 구간을 1개 이상 입력하세요.";
                case ErrorCodes.RequestIdConflict: return "요청이 중복되었습니다. 다시 시도하세요.";
                case ErrorCodes.RateLimited: return "요청이 너무 많습니다. 잠시 후 다시 시도하세요.";
                case ErrorCodes.InvalidRequest: return "잘못된 요청입니다.";
                case ErrorCodes.NotConnected: return "서버에 연결되어 있지 않습니다.";
                case ErrorCodes.InvalidConnection: return "연결 정보가 올바르지 않습니다.";
                case ErrorCodes.RoomFull: return "방이 가득 찼습니다(4명).";
                case ErrorCodes.RoomEnded: return "게임이 종료된 방입니다.";
                case ErrorCodes.GameStarted: return "이미 시작된 게임입니다.";
                case ErrorCodes.InvalidName: return "이름은 1~32자로 입력하세요.";
                case ErrorCodes.InvalidReconnectToken: return "재접속 정보가 만료되었습니다.";
                case ErrorCodes.HostOnly: return "방장만 할 수 있습니다.";
                case ErrorCodes.NotAllReady: return "4명이 모두 준비해야 시작할 수 있습니다.";
                case ErrorCodes.DeadlineExceeded: return "제한 시간이 지나 요청이 처리되지 않았습니다.";
                case ErrorCodes.OrderLocked: return "이미 주문이 확정되었습니다.";
                case ErrorCodes.GamePaused: return "게임이 일시정지되었습니다. 방장이 재개하면 진행할 수 있습니다.";
                case ErrorCodes.Kicked: return "방장에 의해 강퇴되었습니다.";
                case "HOST_DISCONNECTED": return "방장의 연결이 끊겨 게임이 종료되었습니다.";
                case "GAME_COMPLETE": return "게임이 끝났습니다.";
                case null:
                case "": return "";
                default: return "요청을 처리하지 못했습니다. (" + errorCode + ")";
            }
        }
    }
}
