using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Bất cứ vật nào có thể tương tác bằng phím E.
    /// Cài trên trigger collider để KD_Interactor phát hiện được.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Chữ hiển thị trên prompt (vd: "Nhặt thư mật").</summary>
        string Prompt { get; }

        /// <summary>Còn tương tác được không (đã dùng xong thì false).</summary>
        bool CanInteract { get; }

        /// <summary>Vị trí để tính khoảng cách / hiển thị prompt.</summary>
        Vector3 Position { get; }

        /// <summary>Thực thi khi người chơi bấm E.</summary>
        void Interact(GameObject player);
    }
}
