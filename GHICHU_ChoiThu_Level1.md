# Ghi chú — Bước "Dựng chơi thử" Level 1

Mục tiêu bước này: biến map bối cảnh thành **đi được** — spawn Kim Đồng, camera bám theo, đi từ điểm xuất phát tới điểm rút.

## Đã làm gì

### 0. Chống lag — Streaming theo khoảng cách (MỚI)
- **KD_ChunkStreamer.cs** — thay vì render CẢ map cùng lúc, chỉ bật vật thể **ở gần** người chơi, đi tới đâu hiện tới đó.
  - Trong bán kính `showRadius` (mặc định 46m): hiện.
  - Ngoài `hideRadius` (60m): ẩn (đằng nào cũng bị sương che) → giảm mạnh triangle/draw-call mỗi frame.
  - Cull: cây, đá, cỏ, chi tiết nền, biên rừng, landmark, world dressing.
  - **KHÔNG** cull (luôn hiện làm nền): terrain, núi xa (`Nen_NuiXa`), rừng nền backdrop (`BoiCanh_Props`), nước, đèn.
  - **Tự cài khi bấm Play** (RuntimeInitializeOnLoadMethod) — không cần đặt sẵn, không cần menu.
  - Chỉnh xa/gần: sửa `showRadius` / `hideRadius` trên object `ChunkStreamer (auto)` lúc Play, hoặc trong script.

### 1. Script điều khiển (Assets/Scripts)
- **KD_PlayerController.cs** — điều khiển Kim Đồng:
  - Di chuyển: `W A S D` hoặc phím mũi tên (theo hướng camera).
  - Chạy nhanh: giữ `Left Shift`.
  - Có trọng lực + bám đất (CharacterController), tự xoay mặt theo hướng đi.
- **KD_CameraFollow.cs** — camera third-person bám nhân vật:
  - Giữ khoảng cách mượt, luôn nhìn Kim Đồng.
  - Xoay quanh nhân vật: giữ **chuột phải** + rê chuột.
- **KD_ExtractionTrigger.cs** — vùng điểm rút:
  - Kim Đồng chạm vào → log "HOÀN THÀNH MÀN" (sau nối vào UI thắng/thua).

### 2. Editor dựng cảnh (Assets/Editor)
- **KimDongPlaythroughSetup.cs** — dựng rig chơi thử lên **scene đang có** (KHÔNG gen lại map):
  - Tạo `Player_KimDong` (tạm dùng capsule xanh + chấm vàng chỉ hướng) tại mốc `SPAWN_KimDong`.
  - Gắn camera bám theo nhân vật.
  - Cắm **beacon phát sáng** ở các mốc để dễ định hướng:
    - Vàng = mốc tutorial (nhặt thư, nấp bụi, ngụy trang trâu, lội suối).
    - Đỏ = khu nguy hiểm (trạm gác).
    - Xanh lá cao = **điểm rút** (đích).
  - Toàn bộ gom trong nhóm `=== PLAYTHROUGH RIG ===` (chạy lại không bị nhân đôi).

## Cách chơi thử
1. Mở scene `Assets/Scenes/Level1_Realistic.unity`.
2. Nhấn **Play** (hoặc menu `Kim Đồng ▶ Xem ngay`).
3. Dùng `WASD` đi theo các cột sáng vàng → tránh cột đỏ → tới cột xanh lá (điểm rút).

## Chạy lại setup nếu cần
- Menu: **Kim Đồng → ▶▶ Dựng Chơi Thử (Player + Camera)**.

## Lưu ý / giới hạn hiện tại (làm tiếp sau)
- Nhân vật đang là **capsule placeholder** — chưa có model Kim Đồng (máy chỉ có `Dog.glb`). Có thể thay bằng model người sau, giữ nguyên script.
- Chưa có **animation** đi/đứng.
- Chưa có **AI lính/chó**, **cơ chế ẩn nấp trong bụi**, **ngụy trang trâu**, **UI nhiệm vụ** — đây là các bước kế tiếp.
- Collider: props trong Zone 1–5 + terrain đã có sẵn; cây trang trí ở xa (AAA/rừng nền) cố tình không có collider để nhẹ máy.

## Bước tiếp theo đề xuất
1. Thay capsule bằng model Kim Đồng + animation.
2. Tutorial từng zone (trigger + gợi ý UI + điều kiện qua màn).
3. AI patrol lính (theo `PatrolRoute_Outpost`) + chó săn + tầm phát hiện.
4. Cơ chế ẩn nấp (trong bụi = khó bị thấy) + ngụy trang trâu.
5. HUD + màn thắng/thua.
