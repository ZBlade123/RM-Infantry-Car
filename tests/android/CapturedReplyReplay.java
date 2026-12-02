import java.io.BufferedReader;
import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.util.HexFormat;

// JDK 17, offline: replay the recorded reply through the Android V4 text reader.
final class CapturedReplyReplay {
    public static void main(String[] args) throws Exception {
        byte[] captured = HexFormat.of().parseHex("A55AD18207030800F24102004E");
        String text = "cal sign 1 1 -1 -1 trim 0 0 0 0 limit 650";
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        bytes.write(captured);
        bytes.write((text + "\r\n").getBytes(StandardCharsets.UTF_8));

        try (BufferedReader input = new BufferedReader(new InputStreamReader(
                new ByteArrayInputStream(bytes.toByteArray()), StandardCharsets.UTF_8))) {
            String line = input.readLine();
            if (line == null || !line.endsWith(text) || line.equals(text) || input.readLine() != null)
                throw new AssertionError("Expected the frame and text to arrive as one mixed line");
            if (line.contains("RM-INFANTRY-CAR") || line.trim().startsWith("PONG"))
                throw new AssertionError("Unexpected V4 text-handshake match");
            System.out.println("Reproduced: the binary PONG and the next text reply become one line; V4 does not recognize the PONG.");
        }
    }
}
