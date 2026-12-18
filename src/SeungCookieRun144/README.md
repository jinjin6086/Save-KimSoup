# 승쿠런 1.44 소스 (1.43 최종본 기반 최적화)

1.43 실행 파일 안의 게임 DLL을 ILSpy로 복원한 소스에 최적화와 버그 수정만 더했습니다.
게임 규칙·밸런스·연출은 1.43과 같습니다. 복원 소스를 수정 없이 다시 빌드한 DLL을 다시 디컴파일해
원본과 대조했고, 차이는 컴파일러 버전에 따른 같은 의미의 코드 배치뿐이었습니다.

## 바꾼 파일

| 파일 | 내용 |
| --- | --- |
| `CookieRunVS2026/FastBlit.cs` (새 파일) | 반투명·틴트·실루엣 그리기 고속 경로, 고정 색보정 캐시, 시간정지 층 부분 합성 |
| `CookieRunVS2026/FramePacer.cs` (새 파일) | DWM 합성 주기에 맞춘 렌더 루프(60Hz 화면에서 64Hz 타이머로 생기던 끊김 제거) |
| `CookieRunVS2026/SystemTuning.cs` (새 파일) | 1ms 타이머, Win11 전력 제한 해제, 보통 이상 우선순위, 저지연 GC |
| `CookieRunVS2026/GameForm.cs` | 한/영키(IME) 수정, 타이머 본문을 `AdvanceFrame()`으로 분리, 제목 1.44 |
| `CookieRunVS2026/Program.cs` | 프레임 페이서·시스템 튜닝 연결 |
| `CookieRunVS2026/GamePanel.cs` | 15곳의 ColorMatrix 그리기를 `DrawImageMatrix`로, 스토리 배경·최종 연출 흑백 인물 색보정 캐시, 시간정지 층 합성, 이름 입력칸 한글 IME 허용 |
| `Game.csproj` | 단일 exe, .NET 10.0.12 자체 포함, ReadyToRun, GC 설정 |

### 왜 느렸나

- **ColorMatrix 반투명 그리기**: GDI+는 `ImageAttributes`에 색상행렬이 있으면 그릴 때마다 원본 이미지 전체를
  비-프리멀티플라이 ARGB로 바꾸고 픽셀마다 5×5 실수 행렬을 계산한 뒤 느린 경로로 그립니다. 퓨리오소 분신
  1개에 이런 그리기가 20번 넘게, 대사 장면 초상화는 매 프레임 고품질 바이큐빅 확대와 함께 일어났습니다.
  `DrawImageMatrix`는 행렬이 채널을 섞지 않을 때(투명도·틴트·단색 실루엣) 같은 결과를 정수 프리멀티플라이
  연산으로 재사용 버퍼에 만들고 GDI+의 빠른 경로로 그립니다. 그 밖의 행렬은 원래대로 GDI+가 처리합니다.
  수치 검증: 무작위 20만 픽셀에서 GDI+ 공식 대비 최대 오차 1/255.
- **스토리 컷신 배경**: 전체 화면 배경에 매 프레임 같은 색 혼합 행렬을 적용 → 처음 한 번만 GDI+로 변환해 저장.
- **시간정지**: 화면 전체 크기의 투명 층을 매 프레임 합성 → 16줄 단위로 그림이 있는 가로 구간만 합성.
- **한/영키**: 한글 모드에서 키를 누르면 `ProcessKey(229)`, 떼면 실제 키가 와서 "눌린 키" 목록이 꼬임 →
  게임 화면 IME 끄기 + `ImmGetVirtualKey`로 실제 키 복원.

## 실행 옵션

- `--legacy-timer` : 1.43과 같은 WinForms 타이머 방식
- `--pacer-log` : 실행 폴더의 `frame-pacing-log.txt`에 5초마다 프레임 간격 통계

## 빌드

```
dotnet publish -c Release -o out      # .NET 10 SDK, Linux에서도 EnableWindowsTargeting으로 가능
```

`out/승쿠런 1.44 버전.exe` 옆에 1.43 ZIP의 `Assets` 폴더를 둡니다.
선택: `python3 tools/pngopt.py Assets` 로 PNG 무손실 재압축(픽셀 동일 검증 후 교체).
`tools/unbundle.py`는 단일 exe 안의 DLL을 꺼내는 도구입니다.
