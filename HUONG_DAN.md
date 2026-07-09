# Kim Đồng — Bước Chân Thầm Lặng
## Hướng dẫn A-Z (bạn chưa cần làm gì thủ công)

Project Unity 6 đã được chuẩn bị tại: **`D:\KD`**

---

## Bước 1 — Mở project (1 phút)

1. Mở **Unity Hub**
2. **Add** → chọn folder `D:\KD`
3. Chọn Unity **6000.4.6f1** (Unity 6)
4. Đợi Unity import lần đầu (3–10 phút)

---

## Bước 2 — Chạy Setup tự động (1 click)

Trong Unity menu:

```
Kim Đồng → ★ Setup A-Z (Full Auto)
```

Script sẽ tự động:
- Tạo **11 Prefab** từ GLB (scale chuẩn: Home 4m, Cay 10m…)
- Tạo **Ground** 80×30m
- Tạo **Camera isometric** + **ánh sáng**
- **Dựng Map Level 1** (4 zone)
- Lưu scene: `Assets/Scenes/Level1_Tutorial.unity`

---

## Bước 3 — Xem map

1. Mở scene `Assets/Scenes/Level1_Tutorial.unity`
2. Trong **Hierarchy** tìm: `--- LEVEL 1 ENVIRONMENT ---`
3. Nhấn phím **F** (focus) khi chọn root đó
4. Bật **Scene View** góc isometric

---

## Cấu trúc thư mục

```
D:\KD\
├── Assets\
│   ├── Models\Environment\   ← GLB map (Home, Cay, BR…)
│   ├── Models\Props\         ← Thu, Sao, Trau
│   ├── Models\Characters\    ← Dog
│   ├── Animations\           ← KD, CB, LinhPhap (bước sau)
│   ├── Prefabs\Level1\       ← Prefab tự tạo
│   ├── Scenes\               ← Level1_Tutorial.unity
│   └── Editor\               ← Tool tự động
├── Animation\                ← (bản gốc, giữ backup)
└── New folder\               ← (bản gốc GLB, giữ backup)
```

---

## Menu tools

| Menu | Mô tả |
|------|--------|
| **★ Setup A-Z (Full Auto)** | Làm tất cả từ đầu |
| **Level 1 Scene Builder** | Build lại map thủ công (nếu cần) |
| **Auto-Load Prefabs From Folder** | Nạp prefab đã tạo sẵn |

---

## Map Level 1 — Tọa độ

| Zone | Asset | Position (X, Y, Z) |
|------|-------|-------------------|
| Village | Home | (0, 0, 0) |
| Village | Thu | local trong Home (0, 0.8, 0) |
| Village | Cay ×2 | (8,0,5), (12,0,-6) |
| Village | BR ×3 | (6,0,2), (10,0,-2), (14,0,3) |
| Pasture | Trau | (22, 0, -4) |
| Pasture | Sao | (22.5, 0, -3.5) |
| Pasture | BR | (18, 0, -4) |
| River | Cau | (40, 0, 0) |
| River | Da ×2 | (40,0,12), (40,0,-12) |
| Outpost | ThapCanh | (48, 0, -4) |
| Outpost | ChoiCanh | (58, 0, 6) |
| Outpost | Dog | (55, 0, 4) |

---

## Nếu gặp lỗi

**URP chưa cài:** Unity sẽ tự tải package khi mở project lần đầu.

**Prefab lệch scale:** Chạy lại **Setup A-Z** sau khi chỉnh GLB.

**Scene trống:** `Kim Đồng → ★ Setup A-Z (Full Auto)` lần nữa.

---

## Bước tiếp theo (sau khi map xong)

1. Gắn nhân vật Kim Đồng (animation folder KD)
2. NavMesh + Dog patrol
3. Stealth / Detection system

*Báo AI trong chat khi map đã hiện trong Unity để làm bước tiếp.*
