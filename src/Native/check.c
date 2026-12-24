#include <tree_sitter/api.h>
#include <stdint.h>
#include <string.h>
extern const TSLanguage *tree_sitter_bsl(void);

extern const TSLanguage *tree_sitter_c_sharp(void);
extern const TSLanguage *tree_sitter_python(void);
extern const TSLanguage *tree_sitter_dart(void);
extern const TSLanguage *tree_sitter_javascript(void);
extern const TSLanguage *tree_sitter_typescript(void);
__declspec(dllexport) int dg_check(const char *data, uint32_t size, int *rows, int capacity, int language) {
    const TSLanguage *grammar;
    switch(language) {
        case 1: grammar=tree_sitter_c_sharp(); break;
        case 2: grammar=tree_sitter_python(); break;
        case 3: grammar=tree_sitter_dart(); break;
        case 4: grammar=tree_sitter_javascript(); break;
        case 5: grammar=tree_sitter_typescript(); break;
        case 6: grammar=tree_sitter_bsl(); break;
        default: return -1;
    }
    TSParser *parser=ts_parser_new();
    if (!parser) return -1;
    if (!ts_parser_set_language(parser,grammar)) {
        ts_parser_delete(parser);
        return -1;
    }
    ts_parser_set_timeout_micros(parser,1000000);
    TSTree *tree=ts_parser_parse_string(parser,NULL,data,size);
    ts_parser_delete(parser);
    if (!tree) return -2;
    TSNode root=ts_tree_root_node(tree);
    int count=0, ignored=0;
    if (ts_node_has_error(root)) {
        TSTreeCursor cursor=ts_tree_cursor_new(root);
        for (;;) {
            TSNode node=ts_tree_cursor_current_node(&cursor);
            if (ts_node_is_error(node)||ts_node_is_missing(node)) {
                // 0.1.6 reports the normal semicolon immediately following a while loop as ERROR.
                TSNode prev=ts_node_prev_sibling(node);
                uint32_t pos=ts_node_start_byte(node);
                if (language==6 && ts_node_is_error(node) && !ts_node_is_null(prev) && pos<size &&
                    ts_node_end_byte(node)==pos+1 && data[pos]==';' &&
                    !strcmp(ts_node_type(prev),"while_statement") && ts_node_end_byte(prev)==pos) {
                    ignored++;
                } else {
                int row=(int)ts_node_start_point(node).row+1;
                if (!count||rows[count-1]!=row) rows[count++]=row;
                if(count>=capacity) break;
                }
            }
            if(ts_node_has_error(node)&&ts_tree_cursor_goto_first_child(&cursor)) continue;
            while(!ts_tree_cursor_goto_next_sibling(&cursor))
                if(!ts_tree_cursor_goto_parent(&cursor)) goto done;
        }
        done:
        ts_tree_cursor_delete(&cursor);
        if(!count && !ignored) rows[count++]=1;
    }
    ts_tree_delete(tree);
    return count;
}
