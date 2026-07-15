namespace KimDong.Gameplay
{
    /// <summary>Trạng thái cảnh giác của lính gác (state machine stealth).</summary>
    public enum AlertState
    {
        Idle,        // đứng yên / chưa tuần tra
        Patrol,      // đi theo lộ trình tuần tra
        Suspicious,  // nghi ngờ (thấy thoáng qua / nghe tiếng) — chậm lại, quay nhìn nguồn
        Investigate, // đi tới vị trí nghi ngờ cuối cùng
        Searching,   // lục soát quanh khu vực vài giây
        Alert,       // đã phát hiện rõ người chơi — truy đuổi
        Catching,    // áp sát cận chiến — grab rồi gọi capture
        Returning,   // mất dấu -> quay về lộ trình
    }

    /// <summary>Trạng thái bị phát hiện tổng hợp hiển thị trên HUD.</summary>
    public enum DetectionState
    {
        Hidden,     // an toàn
        Suspicious, // đang bị nghi ngờ
        Detected,   // bị phát hiện
    }
}
