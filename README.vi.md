# Khai Long Note Sync

*English: [README.md](README.md)*

> **Trạng thái: đồng bộ tab đã nối xong, đã đăng nhập Google thật thành
> công, và đồng bộ giữa hai máy thật đã được xác nhận.**
>
> Cả ba phần giờ đều có mặt. Lõi đồng bộ quyết định hai máy nợ nhau những gì,
> lớp Google đăng nhập qua trình duyệt hệ thống của bạn và nói chuyện với vùng
> ẩn của ứng dụng trong Drive, còn phía trình soạn thảo biến tab ghi chú mới
> thành file cục bộ, nhận nuôi tab cũ chưa lưu qua một hộp thoại bạn kiểm
> soát, tự lưu, hỏi luồng thay đổi, và áp nội dung từ máy khác mà không cướp
> con trỏ của bạn. Một panel trạng thái hiện mọi ghi chú, mọi xung đột và mọi
> thứ cần một con người nhìn qua.
>
> Đây là phần quan trọng trước khi bạn tin nó với bất cứ thứ gì: lần đăng
> nhập thật vào tài khoản Google thật đã thành công ngày 22/12/2026, qua cả
> màn hình đồng ý, và chiều cùng ngày đồng bộ giữa hai máy thật đã được xác
> nhận trọn vẹn: cả hai máy cùng hội tụ về 149 ghi chú, với 1 ghi chú bị
> chốt chặn bí mật giữ lại ở máy gốc của nó. Logic có thể làm mất ghi chú
> được phủ bởi các test tự động, và plugin build
> sạch trong CI. Hãy thử bằng một ghi chú vô hại trước. Đừng nhận nuôi cả một
> màn hình tab nháp cũ ngay ở vòng đầu.
>
> Hai tính chất an toàn đáng biết trước. Chưa đăng nhập thì plugin không đụng
> vào tab nào cả. Và tab đã mở sẵn lúc Notepad++ khởi động không bao giờ được
> nhận nuôi âm thầm, dù bạn sửa chúng nhiều tới đâu — chúng chờ hộp thoại
> nhận nuôi, vì tab nháp cũ chính là nơi những thứ nhạy cảm thường nằm.

## Vì sao plugin này tồn tại

Rất nhiều người dùng Notepad++ theo đúng cách mình dùng: bấm Ctrl+N, gõ một
ghi chú, không bao giờ lưu vào đâu, và tin rằng ngày mai tab vẫn còn ở đó.
Thường thì nó còn thật — trên đúng một máy đó. Ghi chú sống trong thư mục
backup của Notepad++, nên vừa ngồi xuống một máy khác là nó biến mất khỏi tầm
mắt, dù chẳng có gì xóa nó cả.

Khai Long Note Sync ra đời để những tab ghi chú chưa lưu ấy đi theo bạn giữa
các máy Windows qua Google Drive. Bạn gõ ghi chú ở một bàn làm việc, mở
Notepad++ ở một bàn khác, tab đã ở đó và sửa tiếp được ngay. Không phải chọn
thư mục, không phải nhớ tên file, không phải tự gửi chữ cho chính mình qua
email.

## Plugin hoàn chỉnh dự kiến làm gì

Đây là thiết kế, không phải danh sách tính năng của bản hiện tại. Mình không
hứa ngày phát hành.

- **Đăng nhập bằng Google, một lần cho mỗi máy.** Plugin tự nói chuyện với
  Drive API. Bạn không cần cài Google Drive for Desktop, không có ổ ảo nào,
  và tab của bạn không bao giờ mở một file nằm trên đám mây — mỗi máy giữ file
  cục bộ bình thường, nên mạng chết cũng không làm Notepad++ treo hay báo file
  đã biến mất.
- **Ghi chú nằm trong vùng ẩn của ứng dụng.** Plugin xin đúng một quyền hẹp là
  `drive.appdata`, quyền này chỉ mở cánh cửa tới một thư mục ẩn riêng của ứng
  dụng (`appDataFolder`) và không hơn. Plugin không thấy được phần còn lại của
  Drive của bạn — không tài liệu, không ảnh, kể cả tên file cũng không. Đó là
  điều bạn tự kiểm chứng được ngay trên màn hình đồng ý của Google, chứ không
  phải điều bạn phải tin lời mình. Trên màn hình đó, bạn tích ô "See, create,
  and delete its own configuration data in your Google Drive" nhé: Google cho
  đăng nhập xong mà không tích ô đó, nhưng khi ấy đồng bộ không chạy được, và
  plugin sẽ nói rõ rồi mời bạn đăng nhập lại. Mặt trái cũng có thật: ghi chú ẩn không
  hiện trong Drive trên web hay trên điện thoại, nên thiết kế gồm bản cục bộ
  đầy đủ trên từng máy, lệnh xuất toàn bộ. Sao lưu định kỳ vẫn nằm trong danh sách việc, chưa có trong bản dựng. Ẩn cũng không
  có nghĩa là mã hóa; mã hóa bản trên đám mây thuộc giai đoạn sau, và thiết kế
  nói thẳng điều đó.
- **Xung đột thì giữ cả hai bản.** Mỗi phiên bản của một ghi chú được lưu thành
  một file bất biến riêng, nên không máy nào ghi đè được công việc của máy
  khác. Nếu bạn sửa cùng một ghi chú ở hai nơi, plugin đưa bạn xem cả hai bản
  rồi bạn chọn. Nó không lặng lẽ chọn kẻ thắng dựa trên việc máy nào có đồng
  hồ lạc quan hơn. Xóa cũng vậy: đóng tab chỉ là đóng trên máy đó, còn xóa
  khỏi mọi máy là một thao tác riêng, tường minh, và vẫn khôi phục được trong
  một thời gian.
- **Nhận nuôi các tab chưa lưu sẵn có, một cách cẩn thận.** Một quy trình chạy
  một lần sẽ sao lưu `session.xml` và thư mục backup trước tiên, hiện cho bạn
  những tab nó tìm thấy để bạn chọn, rồi tự đối chiếu số lượng sau khi xong.
  Không thứ gì bị xóa, và quy trình này quay lui được.
- **Một panel trạng thái nhìn thấy được thật.** Ghi chú nào đã đồng bộ, nào
  đang chờ mạng, nào đang xung đột, máy nào sửa cuối và lúc nào. Đồng bộ mà
  bạn không nhìn thấy là đồng bộ bạn sẽ không tin, và bạn không tin thì bạn sẽ
  quay lại chép file bằng tay.
- **Chốt chặn không cho đồng bộ bí mật.** Tab chưa lưu chính là nơi người ta dán
  token và khóa riêng "chỉ một phút thôi". Plugin được thiết kế để giữ lại
  những ghi chú rõ ràng chứa thông tin xác thực, để chúng ở cục bộ, và nói cho
  bạn biết lý do. Việc đó giảm rủi ro chứ không xóa được rủi ro, và tài liệu sẽ
  không giả vờ khác đi.

Những việc plugin cố tình không làm: cộng tác thời gian thực, đồng bộ cài đặt
hay plugin khác của Notepad++, đồng bộ thư mục dự án (đó là việc của Git), và
chạm vào file thật bạn đang sửa. Mang nội dung sửa dở chưa lưu của file thật
giữa các máy là chuyện của giai đoạn sau, chính vì lỗi ở đó có thể làm hỏng
file gốc, trong khi lỗi ở phần ghi chú cùng lắm sinh thêm một xung đột để bạn
xử lý.

## Hạn mức dùng chung, nói bằng lời thường

Phần này quan trọng nên mình giải thích theo cách mình muốn được người khác
giải thích cho mình.

Google cấp cho mỗi ứng dụng một hạn mức Drive API — giới hạn số lượt gọi API
ứng dụng được thực hiện trong một khoảng thời gian. Các bản phát hành của
plugin này dùng chung một mã định danh ứng dụng Google, nghĩa là mọi người
dùng plugin đều rút từ cùng một hạn mức đó. Nếu chỉ vài người dùng thì bạn sẽ
không bao giờ nhận ra. Nếu một ngày nó đông người dùng, đồng bộ có thể chậm đi
với tất cả mọi người vào những lúc bận, vì Google làm chậm các lượt gọi vượt
hạn mức. Mình không có cách nào làm nó nhanh hơn khi chuyện đó xảy ra. Hạn mức
là của Google đặt ra, ở giữa không có máy chủ nào của mình để nâng cấp, và
plugin có khéo đến đâu cũng không đổi được phép tính đó.

Nếu điều đó làm bạn khó chịu thì có một lối ra sạch sẽ, và nó đã nằm trong
menu rồi: bạn tự tạo một dự án Google Cloud riêng — việc đó mất vài phút — rồi
dán mã định danh của riêng bạn ở mục "Mã định danh ứng dụng Google (nâng
cao)". Từ đó hạn mức là của mình bạn. Chính cài đặt đó cũng là cách một bản
dựng từ mã nguồn đăng nhập được, vì chỉ bản phát hành chính thức mới mang sẵn
mã, và khi không có mã thì plugin nói thẳng bằng lời thường. Cách tạo dự án,
kể cả cái bẫy billing ở đoạn dưới, nằm trong
[`docs/google-application-id.md`](docs/google-application-id.md).

Vì vùng ẩn gắn với mã định danh ứng dụng, đổi mã nghĩa là plugin sẽ gặp một
vùng ẩn trống. Thiết kế coi đúng lần chuyển nhà có chủ ý đó là một lần chuyển
nhà, thay vì hiểu nhầm vùng trống thành "mọi thứ đã bị xóa", và lõi đồng bộ
đã từ chối hành động trên một vùng ẩn trống khi không có ý định đã được ghi
lại. Nhưng chính bước chuyển nhà thì chưa dựng, và hộp thoại cài đặt nói rõ
điều đó chứ không giả vờ là có, nên hãy cân nhắc kỹ trước khi đổi mã định
danh trên một máy đang giữ ghi chú thật.

Hai điều liên quan đáng nói rõ:

- **Ghi chú của ai nằm trong Drive của người đó.** Chúng nằm trong vùng ẩn của
  ứng dụng thuộc tài khoản Google mà bạn đã đăng nhập. Mình không thấy được nội
  dung, không thấy tiêu đề, cũng không biết bạn có bao nhiêu ghi chú. Thứ duy
  nhất chủ dự án nhìn thấy là số lượt gọi API tổng hợp — ứng dụng đã gọi bao
  nhiêu lần, chứ không phải ai gọi hay trong đó có gì.
- **Dự án Google Cloud của plugin không gắn billing, không đăng ký bậc trả phí
  nào, và chỉ bật Drive API.** Ở bậc Standard, Drive API không bao giờ sinh
  hóa đơn; lượt gọi vượt hạn mức sẽ bị làm chậm thay vì bị tính tiền. Muốn bị
  tính tiền thì phải chủ động đăng ký Scaled Tier của Google, và dự án này sẽ
  không bao giờ làm việc đó. Nếu bạn tự tạo dự án riêng cho cài đặt nâng cao ở
  trên mà tài khoản Google của bạn đã có sẵn một tài khoản billing, hãy lưu ý
  rằng Google Cloud Console có thể tự gắn tài khoản billing đó vào dự án mới
  mà không hỏi. Bạn gỡ billing khỏi dự án ngay sau khi tạo, rồi kiểm tra lại
  tận mắt xem nó đã thật sự không còn ở đó chưa. Bạn không cần billing cho bất
  cứ việc gì trong chuyện này.

## Nhật ký chẩn đoán

Thiết kế đồng bộ dựa trên ba hành vi của Notepad++ mà tài liệu chính thức
không chốt rõ, và một bản spike ghi nhật ký trên máy thật đã trả lời tử tế câu
đầu tiên:

1. Khi Notepad++ khôi phục một phiên có tab chưa lưu, các thông báo lúc khởi
   động đến theo thứ tự nào?
2. Notepad++ gọi tên một tab chưa có file ra sao, và mã buffer có đủ ổn định để
   theo dõi một tab bằng nó không?
3. Notepad++ thật sự ghi `session.xml` và thư mục backup khi nào — liên tục
   trong lúc chạy, hay chỉ lúc thoát?

Nhật ký ở lại sau khi các lệnh thử của spike rời khỏi menu, vì một nhật ký
xuất ra được là cách lỗi thật tiếp theo được hiểu đúng. Menu vẫn có đánh dấu
mốc, chụp trạng thái tab và phiên hiện tại, bật/tắt ghi nhật ký, thư mục nhật
ký, và xuất một bản đã che đường dẫn. Nó ghi metadata và kết quả đồng bộ,
không bao giờ ghi nội dung ghi chú.

**Ngôn ngữ giao diện.** Mặc định plugin theo Notepad++: Notepad++ tiếng Việt thì
plugin tiếng Việt, mọi trường hợp còn lại là tiếng Anh, kể cả bản Notepad++ cũ
không trả lời được câu hỏi đó. Bạn cũng tự chọn được ở ba mục song ngữ
**Language / Ngôn ngữ** cuối menu plugin, nơi mỗi ngôn ngữ tự gọi tên mình, nên
không ai phải đọc được menu hiện tại mới tìm thấy đường ra. Hộp thoại đổi ngay,
còn nhãn menu đổi ở lần khởi động Notepad++ kế tiếp vì menu được dựng lúc nạp
plugin, và hộp thoại xác nhận sẽ nói rõ điều đó bằng chính ngôn ngữ bạn vừa
chọn. Khóa trong nhật ký luôn là tiếng Anh ổn định bất kể bạn chọn gì, để nhật
ký hai máy còn đối chiếu được với nhau.

Nhật ký nằm ở `<thư mục cấu hình plugin>\KhaiLongNoteSync\spike-logs\`, tên
dạng `spike-YYYYMMDD-HHmmss-pid<PID>.log`. Chúng chứa metadata, trong đó có
đường dẫn của những file bạn đang mở. Bạn hãy đọc nhật ký trước khi gửi nó đi
bất cứ đâu, và dùng bản xuất đã che đường dẫn nếu định đăng ở nơi công khai.

Hướng dẫn test từng bước nằm ở
[`docs/huong-dan-test-spike.md`](docs/huong-dan-test-spike.md). Hướng dẫn bắt
đầu bằng việc sao lưu phiên làm việc của bạn và khuyên thử vòng đầu trên một
bản portable dùng một lần của Notepad++ trước khi để bất cứ thứ gì ở đây tới
gần những ghi chú bạn thật sự quan tâm. Lời khuyên đó không phải viết cho có.
Mong bạn nghe theo.

CI build hai artifact là `KhaiLongNoteSync-spike-x64` và
`KhaiLongNoteSync-spike-x86`, mỗi artifact chứa
`KhaiLongNoteSync/KhaiLongNoteSync.dll`. Bạn chọn bản khớp với Notepad++ của
mình (Help → Debug Info sẽ cho bạn biết), rồi chép nguyên thư mục
`KhaiLongNoteSync` vào thư mục `plugins` của Notepad++.

**Kiểm tra file tải về trước khi cài.** DLL chưa có chữ ký số nên Windows
SmartScreen có thể cảnh báo nhà phát hành không rõ, và một file nhị phân
chưa ký mà có nói chuyện với mạng là đúng thứ vài hãng antivirus đoán nhầm.
Vì vậy mỗi bản phát hành đều được quét trên
[VirusTotal](https://www.virustotal.com/gui/home/upload), và ghi chú phát
hành công bố SHA-256 của từng zip cạnh kết quả quét: bạn băm file mình tải
(`Get-FileHash` trong PowerShell), đối chiếu với ghi chú, rồi mở link
VirusTotal để xem bản quét của đúng những byte đó. Quét sạch nghĩa là hôm
đó nhiều hãng không phát hiện gì; đó là bằng chứng, không phải chứng nhận,
và [RELEASE.md](RELEASE.md) nói thẳng nó chứng minh được gì và không chứng
minh được gì. Mã băm và link quét của từng bản nằm ở
[lịch sử phát hành](RELEASE.md#release-history) — bản 0.1.9.0, quét ngày
28/12/2026, x64 là 0/68 và x86 là 0/67
([x64](https://www.virustotal.com/gui/file/c873160cac0ff938bee3fe3c62f9587303854213ff9566edff30f6d726397ad2),
[x86](https://www.virustotal.com/gui/file/fb213ae4cf81f678a3521c02976496b15ffb27b0a4b9a247d69855e4e2a41574)).
Từ bản 0.1.9.0, hộp thoại báo bản mới và panel còn có nút
**Cập nhật ngay**, mô tả ở dưới.

Phát hành là tự động: nâng số phiên bản trong code rồi đẩy lên `main` là workflow dựng hai zip trước, xong mới tạo thẻ và bản phát hành, không bao giờ có bản phát hành trống chờ file. Lượt đẩy không nâng phiên bản thì không phát hành gì cả.

**Bản mới tự thông báo, nút "Cập nhật ngay" tự cài.** Mỗi ngày một lần, sau
lượt đồng bộ đầu, plugin hỏi API công khai của GitHub xem có bản phát hành
mới hơn không — không token, không tài khoản, và lượt kiểm tra lỗi hay bị
giới hạn tần suất chỉ là một dòng nhật ký, không phải hộp thoại làm phiền.
Khi có bản mới, panel và một hộp thoại ngắn đưa nút **Cập nhật ngay**, mở
trang phát hành, bỏ qua phiên bản đó, hoặc tắt kiểm tra mỗi ngày. Cập nhật
ngay tải zip của chính dự án này đúng kiến trúc máy bạn, đối chiếu SHA-256
với mã GitHub công bố cho file và mã trong ghi chú phát hành — lệch mã là
bỏ bản tải, không cài gì cả — để DLL mới chờ cạnh cài đặt của bạn, sao lưu
DLL hiện tại, rồi chỉ thay sau khi Notepad++ đóng hẳn, mở lại Notepad++ nếu
bạn chọn vậy. Thư mục plugin nằm trong Program Files thì Windows xin quyền
quản trị cho việc thay đó; từ chối thì bản hiện tại giữ nguyên. Cài tay từ
trang phát hành, đối chiếu SHA-256 và link VirusTotal như trên, vẫn chạy
như trước. Không bấm nút thì không có gì tự tải hay tự cài: một plugin lặng
lẽ tải mã từ mạng về chạy thì đáng bị mọi hãng antivirus gắn cờ.

## Tự build từ mã nguồn

Plugin viết bằng C# trên .NET Framework 4.8, dựng trên khung
[NppCSharpPluginPack](https://github.com/molsonkiko/NppCSharpPluginPack). CI
chạy trên runner `windows-2022` được ghim cố định, vì các image runner mới hơn
đã có báo cáo thiếu .NET Framework 4.8 Developer Pack, còn bước viết lại IL
của khung thì đủ cũ để mình không muốn tình cờ khám phá giới hạn của nó.

Muốn build tại máy mình, bạn cần Windows với Visual Studio 2022 và .NET
Framework 4.8 Developer Pack, rồi chạy MSBuild với `KhaiLongNoteSync.sln` ở gốc repo theo
cấu hình x64 hoặc x86. Workflow CI trong `.github/workflows/` là công thức có
thẩm quyền — nếu đoạn này và workflow có lúc nào không khớp nhau thì bạn tin
workflow. Bước CopyBin của khung, vốn chép thẳng DLL vừa build vào Program
Files sau mỗi lần build, đã bị bỏ khi nạp khung vào đây; build ở repo này
không gây tác dụng phụ nào ngoài thư mục `bin/`.

Trong repo này không có bí mật nào. Bản phát hành lấy client ID và client
secret của Google từ môi trường dựng — GitHub Actions secrets tên
`GOOGLE_OAUTH_CLIENT_ID` và `GOOGLE_OAUTH_CLIENT_SECRET` — rồi MSBuild sinh ra
một file bị .gitignore chặn; bản dựng không có hai thứ đó sẽ ghi một file trống
đè lên, nên một bản thường không bao giờ thừa hưởng mã của bản phát hành qua
biên dịch tăng dần. Với ứng dụng máy tính, chính Google cũng nói thẳng rằng
client không thật sự giữ được bí mật vì nó đi
kèm trong DLL, nhưng không rải nó khắp nơi vẫn là thói quen đúng.

## Giấy phép và ghi công

Apache License 2.0. Bạn cứ dùng, fork, sửa, phát hành bản của riêng mình — đó
chính là lý do dự án này nằm ở nơi công khai ngay từ đầu.

Khung plugin C# là
[NppCSharpPluginPack](https://github.com/molsonkiko/NppCSharpPluginPack), cũng
theo Apache 2.0. Notepad++ là công sức của các tác giả và người đóng góp của
chính nó; plugin này là một dự án độc lập, không liên kết với họ và không được
họ bảo chứng, và cũng không liên kết với Google.

## Đóng góp

Lúc này đóng góp hữu ích nhất không phải là mã. Đó là một file nhật ký chẩn đoán từ
một máy Windows thật, nhất là nếu cách cài đặt của bạn hơi khác thường: bản
portable, `-settingsDir` riêng, cloud settings đang bật, cửa sổ Notepad++ thứ
hai, chế độ tối, những tab mang tên không đến từ file nào. Bạn cho mình biết
phiên bản Notepad++, nó là x64 hay x86, và bước nào trong hướng dẫn test hành
xử khác với mô tả. Hãy che đường dẫn trong nhật ký trước nếu bạn đính kèm nó
vào một issue công khai — plugin có sẵn lệnh đúng cho việc đó.

Ngoài ra, issue và pull request đều được chào đón. Mình chỉ xin bạn tôn trọng
hai quy tắc nền, vì chúng là lý do plugin này tồn tại: không thay đổi nào được
phép làm mất hay ghi đè một ghi chú trong im lặng, và không thay đổi nào được
nới quyền Google vượt quá `drive.appdata` nếu không có một lý do rất tốt và
rất công khai. Khi mã không chắc hai thứ có phải cùng một ghi chú hay không, nó
phải hỏi hoặc giữ cả hai. Một bản trùng nhìn thấy được chỉ là phiền toái; một
lần gán sai trong im lặng là mất dữ liệu.
