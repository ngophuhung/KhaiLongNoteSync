# Hướng dẫn test bản spike KhaiLongNoteSync

Bản spike này **chưa đồng bộ gì cả**. Nó chỉ ghi nhật ký metadata để trả lời ba
câu hỏi về cách Notepad++ hành xử, những câu mà tài liệu chính thức không chốt
rõ:

1. Lúc Notepad++ khởi động và khôi phục phiên cũ, các thông báo đến theo thứ tự
   nào?
2. Tab chưa có file được gọi tên ra sao, và mã buffer có ổn định đủ để theo dõi
   một tab bằng nó không?
3. `session.xml` và thư mục `backup` được ghi khi nào — liên tục trong lúc
   chạy, hay chỉ lúc thoát?

Spike không đăng nhập Google, không ghi nội dung tab của bạn vào nhật ký, và
không tự sửa, tự lưu hay tự đóng tab nào bạn đang làm dở. Hai lệnh duy nhất tạo
ra thứ gì đó là lệnh tạo tab thử trống và lệnh tạo file thử của chính spike.

Toàn bộ buổi test mất khoảng 30–45 phút, trong đó có vài phút chỉ để máy ngồi
yên. Bạn không cần làm hết trong một lần ngồi, nhưng các bước nên đi theo đúng
thứ tự, vì cảnh của bước sau dựa trên cảnh bước trước để lại.

---

## 1. Sao lưu trước mọi thứ

Đừng bỏ qua phần này, kể cả khi bạn định thử trên bản portable riêng. Bản sao
lưu là thứ biến mọi sự cố trong buổi test thành phiền toái thay vì mất ghi chú.

### Phiên làm việc của bạn nằm ở đâu

| Kiểu cài | `session.xml` và thư mục `backup` |
|---|---|
| Cài thường (bộ cài đặt) | `%AppData%\Notepad++\` — thường là `C:\Users\YourName\AppData\Roaming\Notepad++\` |
| Portable | Ngay cạnh `notepad++.exe`, trong cùng thư mục portable. Dấu hiệu nhận biết: có file `doLocalConf.xml` nằm cạnh file exe |
| Dùng `-settingsDir` | Trong thư mục bạn đã chỉ định bằng tham số đó |

Một ngoại lệ dễ gây nhầm: nếu bạn bật cloud settings, phần lớn cài đặt chuyển
sang thư mục đám mây nhưng `session.xml` thì **không** đi theo. Nó vẫn ở chỗ cũ
theo bảng trên.

### Cách sao lưu

1. Đóng hẳn Notepad++ trước, để nó ghi xong phiên rồi mới chép. Kiểm tra khay hệ
   thống nữa, vì nếu bạn bật tùy chọn thu nhỏ xuống khay thì cửa sổ đóng chưa
   chắc tiến trình đã thoát.
2. Mở PowerShell và chạy khối dưới đây cho bản cài thường:

```powershell
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$dest = "$env:USERPROFILE\Documents\notepadpp-sao-luu-$stamp"
New-Item -ItemType Directory -Path $dest | Out-Null
Copy-Item "$env:APPDATA\Notepad++\session.xml" $dest -ErrorAction SilentlyContinue
Copy-Item "$env:APPDATA\Notepad++\session.xml.inCaseOfCorruption.bak" $dest -ErrorAction SilentlyContinue
Copy-Item "$env:APPDATA\Notepad++\backup" $dest -Recurse -ErrorAction SilentlyContinue
"Thu muc sao luu: $dest"
"So file trong backup: " + (Get-ChildItem "$dest\backup" -ErrorAction SilentlyContinue).Count
```

Với bản portable, bạn thay ba dòng `Copy-Item` bằng đường dẫn portable của mình,
ví dụ:

```powershell
Copy-Item "D:\NotepadPlusPlus-Portable\session.xml" $dest -ErrorAction SilentlyContinue
Copy-Item "D:\NotepadPlusPlus-Portable\session.xml.inCaseOfCorruption.bak" $dest -ErrorAction SilentlyContinue
Copy-Item "D:\NotepadPlusPlus-Portable\backup" $dest -Recurse -ErrorAction SilentlyContinue
```

3. Mở thư mục sao lưu ra xem tận mắt. Phải có `session.xml`, và thư mục `backup`
   phải có số file khớp với con số PowerShell vừa in. Nếu `backup` trống trong
   khi bạn đang có tab chưa lưu, dừng lại ở đây — hoặc bạn chép nhầm thư mục,
   hoặc tùy chọn ảnh chụp phiên đang tắt, và cả hai đều cần rõ ràng trước khi
   đi tiếp.

### Cách khôi phục nếu cần

1. Đóng hẳn Notepad++, kiểm tra cả khay hệ thống.
2. Đừng xóa trạng thái hiện tại. Bạn đổi tên `session.xml` hiện tại thành
   `session.xml.truoc-khi-khoi-phuc` và thư mục `backup` thành
   `backup-truoc-khi-khoi-phuc`, để đường quay lui vẫn còn đó nếu bản sao lưu
   hóa ra không phải bản bạn cần.
3. Chép `session.xml` và thư mục `backup` từ thư mục sao lưu về đúng chỗ cũ.
4. Mở Notepad++ và đối chiếu số tab. Khôi phục đúng thì các tab chưa lưu quay
   lại nguyên như lúc sao lưu.

---

## 2. Chọn đúng bản build và cài spike

### Notepad++ của bạn là x64 hay x86

Trong Notepad++, bạn mở **? (Help) → Debug Info**. Hộp thoại đó ghi rõ phiên bản
Notepad++, kiến trúc 64-bit hay 32-bit, đường dẫn file exe, bạn có đang chạy với
quyền quản trị không, có dùng cấu hình cục bộ (portable) không, cloud settings
có bật không, và danh sách plugin đã nạp. Bạn chép lại hoặc chụp màn hình hộp
thoại này — nó trả lời gần hết những câu sẽ được hỏi khi đọc nhật ký của bạn.

Lưu ý: kiến trúc cần khớp là kiến trúc của **Notepad++ sẽ chạy plugin**, không
phải của Windows. Windows 64-bit chạy Notepad++ 32-bit là chuyện thường, và
trường hợp đó cần bản x86.

### Tải artifact nào

| Notepad++ của bạn | Artifact |
|---|---|
| 64-bit | `KhaiLongNoteSync-spike-x64` |
| 32-bit | `KhaiLongNoteSync-spike-x86` |

Bên trong artifact là một thư mục `KhaiLongNoteSync` chứa `KhaiLongNoteSync.dll`.
Tên thư mục phải trùng tên DLL và phải giữ nguyên như vậy; Notepad++ dựa vào đó
để nạp plugin.

### Mở khóa file tải từ mạng

Windows đánh dấu file tải từ mạng, và dấu đó có thể làm DLL không nạp được mà
không báo lỗi rõ ràng. Cách sạch nhất là mở khóa **trước khi** giải nén: bạn
chuột phải vào file zip vừa tải, chọn **Properties**, và nếu ở dưới cùng tab
General có ô **Unblock** thì tích vào rồi bấm OK. Không có ô đó nghĩa là file
không bị chặn, bạn cứ đi tiếp.

Nếu bạn đã giải nén rồi, PowerShell làm việc tương tự:

```powershell
Get-ChildItem "C:\Users\YourName\Downloads\KhaiLongNoteSync" -Recurse | Unblock-File
```

### Chép vào đúng thư mục plugins

- **Cài thường:** thư mục `plugins` nằm cạnh `notepad++.exe`, thường là
  `C:\Program Files\Notepad++\plugins\` với bản 64-bit và
  `C:\Program Files (x86)\Notepad++\plugins\` với bản 32-bit. Chép vào Program
  Files thường cần quyền quản trị, Windows sẽ hỏi.
- **Portable:** thư mục `plugins` cũng nằm cạnh `notepad++.exe`, trong thư mục
  portable của bạn, ví dụ `D:\NotepadPlusPlus-Portable\plugins\`. Không cần
  quyền quản trị.

Cả hai trường hợp, thứ bạn chép vào là **nguyên thư mục** `KhaiLongNoteSync`,
sao cho đường dẫn cuối cùng là `...\plugins\KhaiLongNoteSync\KhaiLongNoteSync.dll`.
Bẫy hay gặp nhất là lồng thư mục hai lớp,
`plugins\KhaiLongNoteSync\KhaiLongNoteSync\KhaiLongNoteSync.dll`, do giải nén
tạo thêm một lớp. Notepad++ sẽ im lặng không thấy plugin.

**Thứ tự quan trọng:** nếu bạn làm theo lời khuyên ở mục 3 và dựng cảnh portable
trước, hãy dựng cảnh xong và tắt Notepad++ rồi mới chép plugin vào. Bước test
đầu tiên cần một lần khởi động mà plugin có mặt ngay từ đầu trong khi các tab
dang dở đã nằm sẵn trong phiên cũ.

### Kiểm tra plugin đã nạp

Mở Notepad++, vào menu **Plugins**. Phải có mục của KhaiLongNoteSync với các lệnh
sau:

- Đánh dấu mốc test...
- Chụp trạng thái tab và session ngay
- Bật/tắt ghi nhật ký
- Tạo tab thử trống, đặt UTF-8 không BOM
- Tạo và mở file thử của spike
- Lưu file thử bằng NPPM_SAVEFILE
- Mở thư mục nhật ký
- Xuất nhật ký đã che đường dẫn
- Language / Ngôn ngữ: Automatic
- Language / Ngôn ngữ: English
- Language / Ngôn ngữ: Tiếng Việt
- Về bản spike này

Bạn bấm **Về bản spike này** để xem nó tự giới thiệu ra sao, rồi bấm **Mở thư mục
nhật ký** và xác nhận đã có một file `spike-....log` của lần chạy này. Nhật ký
nằm ở `<thư mục cấu hình plugin>\KhaiLongNoteSync\spike-logs\`, tên dạng
`spike-YYYYMMDD-HHmmss-pid<PID>.log`; với bản cài thường thư mục cấu hình plugin
thường là `%AppData%\Notepad++\plugins\config\`, với bản portable là
`plugins\config\` trong thư mục portable. Lệnh trong menu luôn là đường chắc
nhất, vì nó hỏi thẳng Notepad++ thay vì đoán.

Nếu chưa thấy file nhật ký nào, bạn bấm **Bật/tắt ghi nhật ký** đúng một lần,
chờ vài giây, rồi kiểm tra lại — và ghi nhớ là bạn đã phải làm vậy, vì đó là một
dữ kiện cần báo lại. Đừng bấm qua bấm lại để "thử xem", bạn sẽ không biết nhật ký
đang ở trạng thái nào.

Không thấy plugin trong menu thì kiểm tra theo thứ tự này: kiến trúc DLL có khớp
Notepad++ không, thư mục có bị lồng hai lớp không, DLL có còn bị Windows chặn
không, và bạn có đang mở đúng bản Notepad++ mà mình vừa cài plugin vào không.
Help → Debug Info liệt kê plugin đã nạp, nên nó phân biệt được "Notepad++ không
thấy plugin" với "thấy nhưng nạp hỏng".

### Ngôn ngữ của menu

Mặc định plugin theo ngôn ngữ giao diện của Notepad++: Notepad++ tiếng Việt
thì plugin tiếng Việt, mọi trường hợp còn lại là tiếng Anh, kể cả bản
Notepad++ cũ không trả lời được câu hỏi đó. Nếu Notepad++ của bạn để tiếng
Anh, menu plugin sẽ là tiếng Anh, với các mục kiểu "Add a test marker..." và
"Export the log with paths hidden"; các bước dưới đây gọi tên lệnh bằng tiếng
Việt, nên bạn cứ đổi ngôn ngữ trước cho dễ đối chiếu.

Bạn đổi ở **Plugins → KhaiLongNoteSync → Language / Ngôn ngữ: Tiếng Việt**. Ba
mục ngôn ngữ cố tình viết song ngữ và giống nhau ở cả hai bản, để người không
đọc được menu hiện tại vẫn tìm thấy đường ra. Hộp thoại đổi ngay, còn nhãn menu
đổi ở lần khởi động Notepad++ kế tiếp, vì menu được dựng một lần lúc nạp
plugin. Nhật ký không đổi theo ngôn ngữ giao diện: tên sự kiện và khóa trường
luôn là tiếng Anh ổn định.


---

## 3. Dựng cảnh portable để thử vòng đầu

Vòng đầu nên chạy trên một bản portable riêng, với vài tab dang dở dựng sẵn,
trước khi spike tới gần bản Notepad++ đang giữ ghi chú thật của bạn. Lý do không
phải vì spike nguy hiểm — nó chỉ ghi nhật ký — mà vì **các bước test** thì có
chạm vào tab: Replace All trên mọi tài liệu đang mở, đổi tên tab, lưu tab thành
file. Trên bản portable dùng một lần, mọi thao tác đó đều vô hại và bạn dám làm
đúng như hướng dẫn thay vì rón rén bỏ bước.

1. Tải bản portable (zip) từ trang chính thức của Notepad++ và giải nén vào một
   thư mục riêng, ví dụ `D:\NotepadPlusPlus-Portable`. Bạn chọn kiến trúc nào
   cũng được, miễn là artifact spike khớp với kiến trúc của bản portable này.
   Xác nhận có `doLocalConf.xml` cạnh `notepad++.exe`; thiếu file đó thì bản
   này sẽ dùng chung cấu hình với bản cài thường, đúng thứ mình đang tránh.
2. Mở bản portable. Vào **Settings → Preferences → Backup** và xác nhận tùy chọn
   ảnh chụp phiên cùng backup định kỳ (session snapshot and periodic backup)
   đang bật, đồng thời ghi lại nhịp backup đang đặt là bao nhiêu giây. Tắt tùy
   chọn này thì tab chưa lưu không sống qua lần tắt máy, và cảnh dựng sẽ tan.
   Bạn xem luôn **Settings → Preferences → New Document** để ghi lại encoding
   mặc định cho tài liệu mới, và nếu bạn biết tùy chọn dùng dòng đầu làm tên tab
   đang bật hay tắt thì ghi lại cả điều đó.
3. Dựng các tab sau. Gõ nội dung bịa, đừng dán ghi chú thật vào:
   - **Tab A:** Ctrl+N, gõ vài dòng tiếng Việt có dấu, trong đó có chuỗi
     `SPIKE-THU-123` xuất hiện hai lần. Ví dụ dòng đầu: "Họp giao ban, việc cần
     làm trong tuần".
   - **Tab B:** Ctrl+N, gõ vài dòng khác, có `SPIKE-THU-123` đúng một lần, kèm
     vài ký tự dễ làm khó encoding như "đường, ngưỡng, phượng, ữ, Ợ".
   - **Tab C:** Ctrl+N, gõ hai ba dòng, rồi đổi tên tab bằng tay (chuột phải lên
     tab, tìm mục Rename hoặc Đổi tên) thành một tên không đến từ file nào, ví dụ
     "Ghi chú đặt tên tay". Nếu menu chuột phải của phiên bản bạn dùng không có
     mục đổi tên, bạn ghi lại điều đó và để tab nguyên tên — đó cũng là một câu
     trả lời.
   - **Tab D:** tạo một file văn bản thật ngoài Notepad++ trước, ví dụ
     `D:\SpikeTest\file-that.txt` với vài dòng nội dung và một lần
     `SPIKE-THU-123`, mở nó trong bản portable, rồi sửa thêm vài dòng **mà không
     Ctrl+S**. Đây là cảnh "file thật sửa dở" mà thiết kế cần quan sát.
   - Để lại một tab trống chưa gõ gì nếu tiện. Tab rỗng cũng là một trường hợp
     đáng nhìn.
4. Đếm số tab và ghi lại tên từng tab như bạn nhìn thấy. Con số này là mốc đối
   chiếu cho cả buổi test.
5. Tắt hẳn Notepad++ portable. Nếu nó hỏi có lưu gì không, nghĩa là ảnh chụp
   phiên chưa bật đúng; bạn hủy việc tắt, quay lại bước 2, rồi tắt lại.
6. Sao lưu `session.xml` và `backup` của bản portable theo mục 1, rồi chép thư
   mục plugin vào `plugins\` như mục 2.

Từ đây trở đi, mọi bước đều diễn ra trong bản portable này, trừ khi bạn tự quyết
định làm thêm một vòng trên bản thật sau khi vòng portable đã sạch.

---

## 4. Các bước test

Cách dùng mốc: trước mỗi bước, bạn vào **Plugins → KhaiLongNoteSync → Đánh dấu
mốc test...** và nhập đúng nhãn của bước đó. Nhãn viết không dấu để dễ tìm trong
nhật ký. Mốc là thứ biến một file nhật ký dài thành câu chuyện đọc được; thiếu
mốc thì người đọc phải đoán đoạn nào thuộc thao tác nào.

Hai bước không đánh mốc trước được, vì plugin chưa chạy lúc đó: lần khởi động
đầu tiên và lần mở lại ở cuối. Với hai bước ấy, bạn đánh mốc ngay khi menu dùng
được.

### Bước 1 — Khởi động với tab cũ dang dở

- **Mốc:** không có mốc trước. Ngay khi Notepad++ mở xong, bạn đánh mốc
  `01-sau-khoi-dong` trước khi chạm vào tab nào.
- **Làm gì:** mở bản portable, chờ nó khôi phục phiên, đừng bấm vào tab nào vội.
  Đánh mốc, rồi mới nhìn quanh.
- **Bước này trả lời:** câu hỏi lớn nhất của spike. Thông báo mở file và thông
  báo ảnh chụp phiên đến trước hay sau thông báo Notepad++ đã sẵn sàng, thông
  báo ảnh chụp có bắn cho mọi tab bẩn hay chỉ một phần, và tab chưa có file được
  báo tên, đường dẫn ra sao — kể cả tab C mà bạn đã đổi tên bằng tay.
- **Bạn quan sát:** số tab có khớp con số ở mục 3 không, tên từng tab còn nguyên
  không, tab D có còn dấu chưa lưu không, và có tab nào hiện nội dung trống đáng
  lẽ phải có chữ không.

### Bước 2 — Chụp trạng thái ban đầu

- **Mốc:** `02-chup-trang-thai-dau`
- **Làm gì:** bấm **Chụp trạng thái tab và session ngay**.
- **Bước này trả lời:** tại một thời điểm biết chắc, Notepad++ liệt kê được bao
  nhiêu buffer ở cả hai view, mỗi buffer mang mã, đường dẫn, encoding và trạng
  thái bẩn gì, và `session.xml` cùng thư mục `backup` trên đĩa trông ra sao đúng
  lúc đó. Đây là ảnh đối chứng cho mọi bước sau.
- **Bạn quan sát:** lệnh có báo đã chụp xong không, và Notepad++ có khựng lại
  cảm nhận được không.

### Bước 3 — Ctrl+N rồi gõ tiếng Việt có dấu

- **Mốc:** `03-ctrl-n-go-tieng-viet`
- **Làm gì:** bấm Ctrl+N, dừng hai giây, rồi gõ một đoạn tiếng Việt có dấu thật
  sự, có cả chữ hoa có dấu và dấu nặng, ví dụ: "Đường về quê, ngưỡng cửa, phượng
  vỹ, Ợ, Ữ, ĐẶNG". Gõ bằng bộ gõ bạn vẫn dùng, đừng dán, vì bộ gõ tự nó cũng là
  một phần của thực tế cần quan sát.
- **Bước này trả lời:** buffer mới xuất hiện với tên và đường dẫn gì trước khi có
  chữ, encoding mặc định của nó là gì, thông báo sửa đổi đến ra sao trong lúc
  gõ, và tên tab có tự đổi theo dòng đầu không.
- **Bạn quan sát:** tên tab trước và sau khi gõ dòng đầu, encoding hiện ở thanh
  trạng thái góc dưới, và dấu tiếng Việt có hiện đúng không.

### Bước 4 — Để yên vài phút

- **Mốc:** `04-de-yen-bat-dau`, và khi quay lại thì `04-de-yen-xong`
- **Làm gì:** để nguyên Notepad++ như vậy, không gõ, không chuyển tab, trong ít
  nhất 5 phút. Bạn dùng máy làm việc khác cũng được, miễn là đừng đóng hay thu
  nhỏ Notepad++ xuống khay. Quay lại thì đánh mốc xong, rồi bấm **Chụp trạng
  thái tab và session ngay**.
- **Bước này trả lời:** nhịp ghi thật của thư mục `backup` và việc `session.xml`
  có được ghi trong lúc chạy hay chỉ lúc thoát. Đây là câu hỏi thứ ba của spike,
  và nó quyết định plugin hoàn chỉnh được phép tin `session.xml` tới đâu sau một
  lần crash.
- **Bạn quan sát:** gần như không có gì để nhìn, và đó là bình thường. Chỉ cần
  ghi lại bạn đã để yên khoảng bao lâu.

### Bước 5 — Chuyển tab qua lại

- **Mốc:** `05-chuyen-tab`
- **Làm gì:** bấm lần lượt qua mọi tab, mỗi tab dừng một hai giây, rồi quay lại
  tab bạn vừa gõ ở bước 3. Sau đó dùng Ctrl+Tab vài lần nữa.
- **Bước này trả lời:** thông báo kích hoạt buffer có đến đều cho từng tab
  không, mã buffer của cùng một tab có giữ nguyên qua các lần chuyển không, và
  tab chưa từng được kích hoạt từ lúc khởi động hành xử khác gì khi lần đầu được
  mở ra.
- **Bạn quan sát:** có tab nào nạp nội dung chậm thấy rõ, đổi tên, hay mất dấu
  chưa lưu khi bạn bấm tới không.

### Bước 6 — Đổi tên một tab chưa có file

- **Mốc:** `06-doi-ten-tab`
- **Làm gì:** đổi tên tab ở bước 3 thành một tên có dấu tiếng Việt, ví dụ "Ý tưởng
  đang dở". Chuột phải lên tab và tìm mục Rename hoặc Đổi tên. Nếu phiên bản của
  bạn không có mục đó, bạn ghi lại và đi tiếp.
- **Bước này trả lời:** đổi tên tab chưa có file sinh ra thông báo gì, đường dẫn
  Notepad++ báo cho buffer đó đổi theo hay không, và file backup tương ứng có đổi
  tên theo không.
- **Bạn quan sát:** tên tab mới hiện đúng dấu không, và tab có còn dấu chưa lưu
  không.
- **Cảnh báo:** chỉ đổi tên tab thử. Trên bản thật, đổi tên tab ghi chú không làm
  mất nội dung, nhưng nó đổi tên file backup phía sau, nên đừng lấy ghi chú quan
  trọng ra làm vật thí nghiệm.

### Bước 7 — Lưu một tab thử thành file

- **Mốc:** `07-luu-tab-thanh-file`
- **Làm gì:** tạo một tab mới, gõ vài dòng bịa, rồi Ctrl+S và lưu thành
  `D:\SpikeTest\tab-luu-thanh-file.txt`. Sau đó gõ thêm một dòng nữa và để nguyên
  chưa lưu.
- **Bước này trả lời:** khoảnh khắc một buffer chưa có file trở thành file thật
  trông ra sao trong luồng thông báo — mã buffer có giữ nguyên qua lần lưu đầu
  tiên không, và thông báo nào báo đường dẫn mới. Plugin hoàn chỉnh sống nhờ
  khoảnh khắc này, vì đó là lúc một ghi chú mới nhận danh tính.
- **Bạn quan sát:** tiêu đề tab đổi thành gì, và sau khi gõ thêm thì dấu chưa lưu
  có quay lại không.

### Bước 8 — Replace All trên mọi tài liệu đang mở

> **Cảnh báo, bước chạm vào mọi tab.** Replace All in All Opened Documents sửa cả
> những tab đang nằm ở phía sau, kể cả tab bạn không nhìn thấy. Chỉ làm bước này
> trong bản portable, và chỉ với chuỗi `SPIKE-THU-123` mà bạn cố tình gieo vào
> cảnh. Đừng bao giờ chạy nó trên bản Notepad++ đang giữ ghi chú thật với một
> chuỗi "chắc là không trùng đâu". Đường quay lui: chạy Replace All ngược lại
> với hai chuỗi đổi chỗ, hoặc khôi phục bản sao lưu ở mục 1. Ctrl+Z không phải
> đường quay lui đáng tin cho thao tác này, vì nó chỉ hoàn tác ở tài liệu đang
> hoạt động.

- **Mốc:** `08-replace-all`
- **Làm gì:** đứng ở một tab **không** chứa `SPIKE-THU-123` (tab bước 3 chẳng
  hạn), bấm Ctrl+H, tìm `SPIKE-THU-123`, thay bằng `SPIKE-THU-DA-DOI`, rồi bấm
  **Replace All in All Opened Documents**. Ghi lại hộp thoại báo đã thay bao
  nhiêu chỗ. Đóng hộp thoại, chờ vài giây, rồi bấm **Chụp trạng thái tab và
  session ngay** trước khi chuyển sang tab nào bị sửa.
- **Bước này trả lời:** thông báo sửa đổi toàn cục có bắn cho từng buffer bị sửa
  ở phía sau không, hay chỉ cho tài liệu hiện tại. Tài liệu chính thức không nói
  rõ, và câu trả lời quyết định plugin có cần lưới an toàn quét lại hay không.
  (Thiết kế đã có lưới an toàn dù đáp án là gì; bước này cho biết lưới đó sẽ phải
  làm việc nhiều tới đâu.)
- **Bạn quan sát:** số chỗ đã thay mà hộp thoại báo, tab nào bỗng mang dấu chưa
  lưu, và khi bạn bấm sang tab A sau cùng thì nội dung đã đổi thật chưa.

### Bước 9 — Clone tab sang view thứ hai rồi sửa cả hai

- **Mốc:** `09-clone-view-2`
- **Làm gì:** chuột phải lên tab B, chọn **Clone to Other View**. Gõ thêm một dòng
  ở view bên trái, rồi gõ thêm một dòng khác ở view bên phải. Chuyển qua lại giữa
  hai view vài lần.
- **Bước này trả lời:** hai view của cùng một tab có đúng là cùng một mã buffer
  không, và thông báo sửa đổi phân biệt view ra sao. Khóa sai chỗ này thì plugin
  hoàn chỉnh sẽ biến một ghi chú thành hai.
- **Bạn quan sát:** chữ gõ ở một bên có hiện ngay ở bên kia không, và hai tab có
  cùng mang dấu chưa lưu không.

### Bước 10 — Tab thử đặt UTF-8 không BOM

- **Mốc:** `10-tab-utf8`
- **Làm gì:** bấm **Tạo tab thử trống, đặt UTF-8 không BOM**. Nhìn encoding ở
  thanh trạng thái trước khi gõ, rồi gõ vài dòng tiếng Việt có dấu và nhìn lại.
- **Bước này trả lời:** plugin đặt được encoding cho buffer mới chưa bị sửa
  không, và encoding đó có giữ nguyên sau khi có nội dung không. Đây là cơ chế
  plugin hoàn chỉnh định dùng để tab ghi chú mới không rơi vào ANSI tùy cài đặt
  từng máy.
- **Bạn quan sát:** thanh trạng thái ghi encoding gì trước và sau khi gõ. Nếu nó
  không phải UTF-8, đó là kết quả quan trọng chứ không phải bạn làm sai.

### Bước 11 — File thử của spike và NPPM_SAVEFILE

- **Mốc:** `11a-tao-file-thu`, rồi `11b-luu-nppm-savefile`
- **Làm gì:** đánh mốc 11a, bấm **Tạo và mở file thử của spike**. Gõ thêm vài
  dòng vào file thử đó, **đừng** Ctrl+S. Chuyển sang một tab khác để file thử nằm
  ở phía sau. Đánh mốc 11b, rồi bấm **Lưu file thử bằng NPPM_SAVEFILE**.
- **Bước này trả lời:** lệnh lưu theo đường dẫn có lưu được một file đang mở mà
  không cần nó đang hoạt động không, và thông báo nào đến sau đó. Đây là đường
  plugin hoàn chỉnh định dùng thay cho việc đọc nội dung tab nền, việc mà API
  chính thức không cho làm.
- **Bạn quan sát:** dấu chưa lưu trên tab file thử có tắt đi dù bạn đang đứng ở
  tab khác không. Lệnh này chỉ chạm vào file thử của chính spike, không chạm file
  nào của bạn.

### Bước 12 — Cửa sổ Notepad++ thứ hai

> **Cảnh báo nhẹ.** Cửa sổ thứ hai trên cùng một cấu hình là ca mà chính Notepad++
> xử lý dè dặt: backup định kỳ chỉ chạy cho instance đầu tiên, và chỉ một
> instance được ghi file phiên lúc đóng. Trong bản portable thì vô hại. Trên bản
> thật, đừng để cửa sổ thứ hai mở lâu với ghi chú chưa lưu trong đó.

- **Mốc:** `12-cua-so-thu-hai` ở cửa sổ đầu, trước khi mở cửa sổ thứ hai
- **Làm gì:** Notepad++ mặc định chỉ chạy một instance, nên bạn mở cửa sổ thứ hai
  bằng PowerShell hoặc hộp thoại Run:

```powershell
& "D:\NotepadPlusPlus-Portable\notepad++.exe" -multiInst
```

  Trong cửa sổ thứ hai, bạn đánh mốc `12-trong-cua-so-2` nếu menu plugin dùng
  được, tạo một tab mới, gõ vài dòng bịa, chờ khoảng một phút, rồi đóng cửa sổ
  thứ hai. Quay lại cửa sổ đầu và đánh mốc `12-da-dong-cua-so-2`.
- **Bước này trả lời:** plugin nạp ở cả hai instance ra sao (mỗi instance một
  file nhật ký riêng, vì tên nhật ký mang mã tiến trình), instance thứ hai thấy
  phiên và thư mục backup thế nào, và lúc nó đóng thì có gì bị ghi đè không.
  Plugin hoàn chỉnh sẽ phải bầu một instance làm chủ đồng bộ, và bước này cho
  biết cuộc bầu đó diễn ra trên địa hình nào.
- **Bạn quan sát:** cửa sổ thứ hai mở ra với những tab nào, nó có hỏi lưu gì khi
  đóng không, và cửa sổ đầu có báo file nào bị sửa từ bên ngoài không.

### Bước 13 — Đổi chế độ tối

- **Mốc:** `13-che-do-toi`
- **Làm gì:** bật chế độ tối nếu đang tắt, hoặc tắt nếu đang bật. Tùy phiên bản,
  nó nằm ở **Settings → Dark Mode** hoặc trong **Settings → Preferences → Dark
  Mode**. Chờ vài giây, mở menu Plugins ra nhìn, rồi đổi ngược lại trạng thái bạn
  thích và đánh mốc `13-che-do-toi-xong`.
- **Bước này trả lời:** thông báo đổi chế độ tối có đến được plugin C# không, và
  màu sắc Notepad++ cấp cho plugin trông ra sao. Panel trạng thái của bản hoàn
  chỉnh sẽ sống nhờ câu trả lời này.
- **Bạn quan sát:** menu và hộp thoại của spike có đọc được ở cả hai chế độ không,
  có chỗ nào chữ tối trên nền tối không.

### Bước 14 — Tắt hẳn, mở lại, sửa ghi chú cũ mà không Ctrl+S

- **Mốc:** `14-truoc-khi-tat` trước khi tắt. Sau khi mở lại, đánh mốc
  `14-sau-khi-mo-lai` ngay khi menu dùng được.
- **Làm gì:** bấm **Chụp trạng thái tab và session ngay**, đánh mốc trước khi tắt,
  rồi tắt hẳn Notepad++ portable. Chờ khoảng một phút. Mở lại, đánh mốc ngay,
  đừng chạm tab nào trong vài giây đầu. Sau đó bạn mở tab A — ghi chú cũ từ cảnh
  ban đầu — gõ thêm vài dòng, và **không** Ctrl+S. Để yên ít nhất 2 phút, đánh
  mốc `14-sua-ghi-chu-cu-xong`, rồi chụp trạng thái một lần nữa.
- **Bước này trả lời:** vòng đời đầy đủ mà plugin hoàn chỉnh phải chịu được mỗi
  ngày. Lúc tắt thì thông báo nào đến và theo thứ tự nào, `session.xml` được ghi
  ở thời điểm nào, lần khởi động sau khôi phục đúng những gì, mã buffer có liên
  quan gì tới lần chạy trước không, và một ghi chú cũ được sửa tiếp mà không lưu
  thì file backup của nó cập nhật ra sao.
- **Bạn quan sát:** số tab và tên tab sau khi mở lại so với trước khi tắt, tab D
  còn giữ phần sửa dở không, view thứ hai của bước 9 có quay lại không, và có hộp
  thoại nào hỏi về file bị sửa hay phiên hỏng không.

### Bước 15 — Chụp cuối và đóng buổi test

- **Mốc:** `15-ket-thuc`
- **Làm gì:** chụp trạng thái lần cuối, rồi bấm **Mở thư mục nhật ký** và xem bạn
  có bao nhiêu file `spike-....log`. Ít nhất phải có một file cho lần chạy đầu,
  một cho cửa sổ thứ hai ở bước 12, và một cho lần mở lại ở bước 14.
- **Bạn quan sát:** số file nhật ký và kích thước của chúng. File nào 0 byte hoặc
  nhỏ bất thường cũng là dữ kiện, đừng xóa.

---

## 5. Xem nhật ký, gửi lại, và gỡ plugin

### Nhật ký chứa gì, và vì sao bạn nên đọc trước

Nhật ký chứa metadata: thời gian, thông báo, mã buffer, tên tab, encoding,
trạng thái bẩn, và **đường dẫn đầy đủ của những file đang mở**. Nó không chứa
nội dung tab. Nhưng đường dẫn tự nó đã nói khá nhiều — tên thư mục dự án, tên
người dùng Windows, ổ mạng nào bạn dùng — nên bạn hãy mở từng file ra đọc lướt
trước khi gửi đi bất cứ đâu.

Lệnh **Xuất nhật ký đã che đường dẫn** tạo một bản trong đó đường dẫn đã được
che. Bạn dùng bản đó khi đăng ở nơi công khai như issue trên GitHub. Khi gửi
riêng cho người bạn tin và người đó cần chẩn đoán sâu, bản gốc hữu ích hơn, vì
quan hệ giữa các đường dẫn đôi khi chính là manh mối. Dù gửi bản nào, bạn cũng
mở ra xem trước một lượt; che tự động là lưới an toàn, không phải lời bảo đảm.

Lệnh đó mở hộp thoại chọn nơi lưu chuẩn của Windows, mặc định ở thư mục
Documents với tên file có ngày giờ điền sẵn, nên bạn không phải đi tìm trong
AppData. Lưu xong, hộp thoại xác nhận có nút mở thư mục (Explorer mở ra và chọn
sẵn file) và nút mở file. Nhật ký gốc vẫn ở thư mục cấu hình plugin như cũ; chỉ
bản xuất mới do bạn chọn chỗ.

Đừng bao giờ gửi kèm `session.xml` hay thư mục `backup` thật. Thư mục `backup`
chứa nguyên văn các ghi chú chưa lưu của bạn. Nhật ký metadata là đủ cho mọi câu
hỏi của spike.

### Gửi lại những gì

1. **Mọi file `spike-....log` của buổi test**, không chỉ file cuối. Cửa sổ thứ
   hai và lần mở lại nằm ở file riêng, và thiếu chúng thì bước 12 với bước 14 coi
   như chưa làm.
2. **Nội dung Help → Debug Info**: phiên bản Notepad++, x64 hay x86, portable hay
   cài thường, cloud settings có bật không.
3. **Vài dòng về cảnh của bạn**: nhịp backup đang đặt bao nhiêu giây, encoding
   mặc định cho tài liệu mới, bạn dựng cảnh portable hay chạy trên bản thật, và
   số tab lúc bắt đầu.
4. **Bước nào lệch khỏi hướng dẫn.** Menu không có mục đổi tên, hộp thoại lạ xuất
   hiện, tab mất dấu chưa lưu, Notepad++ hỏi lưu lúc tắt — những chỗ lệch đó
   thường đáng giá hơn những bước chạy đúng y như sách. Bạn chỉ cần ghi số bước
   và một câu mô tả.

### Gỡ plugin sạch

1. Đóng hẳn Notepad++, kiểm tra cả khay hệ thống.
2. Xóa thư mục `plugins\KhaiLongNoteSync\`. Với bản cài thường, việc này có thể
   cần quyền quản trị.
3. Nhật ký và cấu hình nằm riêng ở
   `<thư mục cấu hình plugin>\KhaiLongNoteSync\`. Bạn giữ nó cho tới khi chắc
   chắn không cần nhật ký nữa, rồi xóa cả thư mục đó là sạch hẳn. Spike không ghi
   registry, không cài dịch vụ, không để lại gì khác.
4. Mở Notepad++ và xác nhận menu Plugins không còn mục KhaiLongNoteSync, các tab
   vẫn nguyên.

---

## 6. Bảng kết quả (tùy chọn)

Gửi nhật ký là đủ. Bảng này chỉ dành cho lúc bạn muốn ghi nhanh điều mình nhìn
thấy bằng mắt, vì có vài thứ nhật ký không biết được, như hộp thoại lạ hay màu
chữ không đọc nổi. Bạn điền một phần cũng được, bỏ trống hẳn cũng không sao.

| Bước | Đúng như hướng dẫn? | Điều bạn nhìn thấy / chỗ lệch |
|---|---|---|
| Cảnh portable: số tab, nhịp backup, encoding mặc định |  |  |
| 1. Khởi động với tab cũ |  |  |
| 2. Chụp trạng thái đầu |  |  |
| 3. Ctrl+N, gõ tiếng Việt |  |  |
| 4. Để yên vài phút (bao lâu?) |  |  |
| 5. Chuyển tab qua lại |  |  |
| 6. Đổi tên tab |  |  |
| 7. Lưu tab thành file |  |  |
| 8. Replace All (thay bao nhiêu chỗ?) |  |  |
| 9. Clone view thứ hai |  |  |
| 10. Tab thử UTF-8 (thanh trạng thái ghi gì?) |  |  |
| 11. File thử + NPPM_SAVEFILE |  |  |
| 12. Cửa sổ thứ hai |  |  |
| 13. Chế độ tối |  |  |
| 14. Tắt hẳn, mở lại, sửa ghi chú cũ |  |  |
| 15. Số file nhật ký |  |  |

Cảm ơn bạn đã dành máy thật và thời gian thật cho việc này. Một file nhật ký từ
máy thật đáng giá hơn mọi suy luận từ tài liệu, vì tài liệu chính là thứ đang
không chốt được những câu này.
