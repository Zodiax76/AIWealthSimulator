// parse runs Ollama's own tool-call parser (github.com/ollama/ollama/tools at the version go.mod pins) over a model's
// raw output, the way server/routes.go does for /api/chat, and prints what /api/chat would have returned.
//
//	parse <template file> < {"tools": [...], "raw": "<model output>"}
//
// It shows the stage between the model and the app: the text the model wrote, the tool calls the parser found, and
// the content left for the reply. With the Qwen2.5 template the tag is "<tool_call>". Once the tag is seen, the
// parser holds the text back until it can read a call. If it never can, Content() is "" at the end, so the reply
// has neither content nor tool calls.
package main

import (
	"encoding/json"
	"fmt"
	"io"
	"os"

	"github.com/ollama/ollama/api"
	"github.com/ollama/ollama/template"
	"github.com/ollama/ollama/tools"
)

type input struct {
	Tools []api.Tool `json:"tools"`
	Raw   string     `json:"raw"`
}

type call struct {
	Name      string          `json:"name"`
	Arguments json.RawMessage `json:"arguments"`
}

func main() {
	if len(os.Args) != 2 {
		fmt.Fprintln(os.Stderr, "usage: parse <template file> < {\"tools\": [...], \"raw\": \"...\"}")
		os.Exit(2)
	}
	src, err := os.ReadFile(os.Args[1])
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
	tmpl, err := template.Parse(string(src))
	if err != nil {
		fmt.Fprintln(os.Stderr, "template:", err)
		os.Exit(1)
	}
	body, _ := io.ReadAll(os.Stdin)
	var in input
	if err := json.Unmarshal(body, &in); err != nil {
		fmt.Fprintln(os.Stderr, "input:", err)
		os.Exit(1)
	}

	p := tools.NewParser(tmpl.Template, in.Tools)
	calls, content := p.Add(in.Raw)
	// At the end of the stream the route sends toolParser.Content() when nothing else was produced.
	if len(content) == 0 && len(calls) == 0 {
		content = p.Content()
	}
	out := struct {
		Tag       string `json:"tag"`
		ToolCalls []call `json:"tool_calls"`
		Content   string `json:"content"`
		Buffered  string `json:"held_back_by_parser"`
	}{Tag: p.Tag(), Content: content, Buffered: string(p.GetBuffer())}
	for _, c := range calls {
		args, _ := json.Marshal(c.Function.Arguments)
		out.ToolCalls = append(out.ToolCalls, call{Name: c.Function.Name, Arguments: args})
	}
	enc := json.NewEncoder(os.Stdout)
	enc.SetEscapeHTML(false)
	enc.SetIndent("", "  ")
	_ = enc.Encode(out)
}
